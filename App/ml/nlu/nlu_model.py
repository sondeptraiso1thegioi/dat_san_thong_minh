"""Mô hình hiểu tin nhắn chung 1 bộ mã hóa (PhoBERT / XLM-R / BERT bất kỳ) cho 2 việc cùng lúc:
- phân loại ý định (intent) từ vector đầu câu,
- gán nhãn BIO cho từng từ (slot) từ vector của sub-token đầu tiên của từ đó.
Loss = CE(intent) + CE(slot). Dùng chung cho notebook huấn luyện và serve.py.
"""
from __future__ import annotations

import json
import math
import os
import pickle
import random
import time
from dataclasses import asdict, dataclass, field

import numpy as np
import torch
from torch import nn
from transformers import AutoModel, AutoTokenizer, get_linear_schedule_with_warmup

from nlu_common import INTENTS, SLOT_LABELS, bio_to_spans, normalize, tokenize

INTENT2ID = {x: i for i, x in enumerate(INTENTS)}
SLOT2ID = {x: i for i, x in enumerate(SLOT_LABELS)}


# ================================================================ cấu hình
@dataclass
class TrainConfig:
    model_name: str = "vinai/phobert-base-v2"
    use_word_segment: bool = False      # thí nghiệm: tách từ (underthesea) làm hỏng câu không dấu nên mặc định tắt
    max_len: int = 64
    epochs: int = 8
    batch_size: int = 32
    lr: float = 5e-5
    head_lr: float = 1e-3               # 2 lớp đầu ra mới khởi tạo nên học nhanh hơn
    weight_decay: float = 0.01
    warmup_ratio: float = 0.1
    dropout: float = 0.1
    slot_loss_weight: float = 1.0
    seed: int = 42
    fp16: bool = True
    patience: int = 3                   # dừng sớm nếu điểm val không tăng sau N epoch
    extra: dict = field(default_factory=dict)


def set_seed(seed: int):
    random.seed(seed)
    np.random.seed(seed)
    torch.manual_seed(seed)
    torch.cuda.manual_seed_all(seed)


# ================================================================ tách từ
_segmenter = None


def word_groups(tokens: list[str], enabled: bool) -> list[list[int]]:
    """Gom âm tiết thành từ ('cầu','lông' -> 'cầu_lông'). Trả danh sách nhóm chỉ số token.
    underthesea đổi chữ khác đi thì quay về từng âm tiết, để nhãn luôn khớp."""
    single = [[i] for i in range(len(tokens))]
    if not enabled or not tokens:
        return single
    global _segmenter
    if _segmenter is None:
        from underthesea import word_tokenize
        _segmenter = word_tokenize
    try:
        words = _segmenter(" ".join(tokens))
    except Exception:
        return single
    groups, i = [], 0
    for w in words:
        parts = w.split()
        if tokens[i:i + len(parts)] != parts:
            return single
        groups.append(list(range(i, i + len(parts))))
        i += len(parts)
    return groups if i == len(tokens) else single


def split_inconsistent(groups: list[list[int]], tags: list[str]) -> list[list[int]]:
    """Một từ ghép mà các âm tiết thuộc 2 nhãn khác nhau (vd 'tối_mai' = time+date) thì tách lại."""
    out = []
    for g in groups:
        first = tags[g[0]]
        ok = all(tags[j] == "O" for j in g) if first == "O" else all(tags[j] == "I-" + first[2:] for j in g[1:])
        out.extend([g] if ok else [[j] for j in g])
    return out


def group_words(tokens: list[str], groups: list[list[int]], model_name: str) -> list[str]:
    joiner = "_" if "phobert" in model_name.lower() else " "
    return [joiner.join(tokens[j] for j in g) for g in groups]


# ================================================================ mã hóa
def encode_words(words: list[str], tokenizer, max_len: int) -> tuple[list[int], list[int]]:
    """Mỗi từ -> các sub-token; ghi lại vị trí sub-token đầu của từng từ. Cắt bớt nếu quá max_len."""
    ids, first = [tokenizer.cls_token_id], []
    for w in words:
        sub = tokenizer.tokenize(w) or [tokenizer.unk_token]
        sub_ids = tokenizer.convert_tokens_to_ids(sub)
        if len(ids) + len(sub_ids) >= max_len - 1:
            break
        first.append(len(ids))
        ids.extend(sub_ids)
    ids.append(tokenizer.sep_token_id)
    return ids, first


def prepare(rows: list[dict], tokenizer, cfg: TrainConfig) -> list[dict]:
    out = []
    for r in rows:
        groups = word_groups(r["tokens"], cfg.use_word_segment)
        if "tags" in r:
            groups = split_inconsistent(groups, r["tags"])
        words = group_words(r["tokens"], groups, cfg.model_name)
        ids, first = encode_words(words, tokenizer, cfg.max_len)
        item = {"input_ids": ids, "first": first, "groups": groups[:len(first)], "n_tokens": len(r["tokens"])}
        if "tags" in r:
            item["word_labels"] = [SLOT2ID[r["tags"][g[0]]] for g in groups[:len(first)]]
            item["intent"] = INTENT2ID[r["intent"]]
        out.append(item)
    return out


def collate(batch: list[dict], pad_id: int) -> dict:
    n = max(len(b["input_ids"]) for b in batch)
    ids = torch.full((len(batch), n), pad_id, dtype=torch.long)
    mask = torch.zeros((len(batch), n), dtype=torch.long)
    slots = torch.full((len(batch), n), -100, dtype=torch.long)
    for i, b in enumerate(batch):
        ids[i, :len(b["input_ids"])] = torch.tensor(b["input_ids"])
        mask[i, :len(b["input_ids"])] = 1
        if "word_labels" in b:
            for pos, lab in zip(b["first"], b["word_labels"]):
                slots[i, pos] = lab
    out = {"input_ids": ids, "attention_mask": mask, "slot_labels": slots}
    if "intent" in batch[0]:
        out["intent"] = torch.tensor([b["intent"] for b in batch])
    return out


# ================================================================ mô hình
class JointNLU(nn.Module):
    def __init__(self, encoder_path: str, n_intents: int = len(INTENTS), n_slots: int = len(SLOT_LABELS),
                 dropout: float = 0.1):
        super().__init__()
        self.encoder = AutoModel.from_pretrained(encoder_path)
        h = self.encoder.config.hidden_size
        self.dropout = nn.Dropout(dropout)
        self.intent_head = nn.Linear(h, n_intents)
        self.slot_head = nn.Linear(h, n_slots)

    def forward(self, input_ids, attention_mask):
        x = self.encoder(input_ids=input_ids, attention_mask=attention_mask).last_hidden_state
        x = self.dropout(x)
        return self.intent_head(x[:, 0]), self.slot_head(x)


def word_tags_to_tokens(item: dict, word_pred: list[int]) -> list[str]:
    """Nhãn theo từ -> nhãn theo âm tiết (từ 'cầu_lông' = B-sport -> 'cầu' B-sport, 'lông' I-sport)."""
    tags = ["O"] * item["n_tokens"]
    for g, lab in zip(item["groups"], word_pred):
        name = SLOT_LABELS[lab]
        tags[g[0]] = name
        for j in g[1:]:
            tags[j] = "O" if name == "O" else "I-" + name[2:]
    return tags


@torch.no_grad()
def predict_items(model: JointNLU, items: list[dict], pad_id: int, device, batch_size: int = 64):
    model.eval()
    intents, probs, tags = [], [], []
    for k in range(0, len(items), batch_size):
        chunk = items[k:k + batch_size]
        b = collate(chunk, pad_id)
        with torch.autocast(device_type=device.type, enabled=device.type == "cuda"):
            il, sl = model(b["input_ids"].to(device), b["attention_mask"].to(device))
        p = torch.softmax(il.float(), -1).cpu()
        sp = sl.argmax(-1).cpu()
        for i, it in enumerate(chunk):
            intents.append(int(p[i].argmax()))
            probs.append(float(p[i].max()))
            tags.append(word_tags_to_tokens(it, [int(sp[i, pos]) for pos in it["first"]]))
    return intents, probs, tags


# ================================================================ đánh giá
def evaluate_predictions(rows: list[dict], pred_intents: list[str], pred_tags: list[list[str]]) -> dict:
    from seqeval.metrics import classification_report, f1_score
    from sklearn.metrics import accuracy_score, f1_score as f1

    gold_i = [r["intent"] for r in rows]
    gold_t = [r["tags"] for r in rows]
    exact = [gi == pi and gt == pt for gi, pi, gt, pt in zip(gold_i, pred_intents, gold_t, pred_tags)]
    return {
        "n": len(rows),
        "intent_acc": round(accuracy_score(gold_i, pred_intents), 4),
        "intent_macro_f1": round(f1(gold_i, pred_intents, average="macro", zero_division=0), 4),
        "slot_f1": round(float(f1_score(gold_t, pred_tags, zero_division=0)), 4),
        "sentence_acc": round(sum(exact) / max(1, len(exact)), 4),
        "slot_report": classification_report(gold_t, pred_tags, output_dict=True, zero_division=0),
    }


def evaluate_model(model, tokenizer, cfg: TrainConfig, rows: list[dict], device) -> tuple[dict, list]:
    items = prepare(rows, tokenizer, cfg)
    pi, pp, pt = predict_items(model, items, tokenizer.pad_token_id, device)
    names = [INTENTS[i] for i in pi]
    metrics = evaluate_predictions(rows, names, pt)
    preds = [{"text": r["text"], "gold_intent": r["intent"], "pred_intent": n, "conf": round(p, 3),
              "gold_tags": r["tags"], "pred_tags": t, "tokens": r["tokens"]}
             for r, n, p, t in zip(rows, names, pp, pt)]
    return metrics, preds


# ================================================================ huấn luyện
def train(cfg: TrainConfig, train_rows: list[dict], val_rows: list[dict], out_dir: str | None = None,
          log=print) -> tuple[JointNLU, object, dict]:
    set_seed(cfg.seed)
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    tokenizer = AutoTokenizer.from_pretrained(cfg.model_name)
    model = JointNLU(cfg.model_name, dropout=cfg.dropout).to(device)

    tr = prepare(train_rows, tokenizer, cfg)
    pad = tokenizer.pad_token_id
    steps_per_epoch = math.ceil(len(tr) / cfg.batch_size)
    total = steps_per_epoch * cfg.epochs

    enc_params = [(n, p) for n, p in model.named_parameters() if n.startswith("encoder.")]
    no_decay = ("bias", "LayerNorm.weight", "layer_norm.weight")
    groups = [
        {"params": [p for n, p in enc_params if not any(x in n for x in no_decay)], "weight_decay": cfg.weight_decay},
        {"params": [p for n, p in enc_params if any(x in n for x in no_decay)], "weight_decay": 0.0},
        {"params": list(model.intent_head.parameters()) + list(model.slot_head.parameters()), "lr": cfg.head_lr,
         "weight_decay": 0.0},
    ]
    opt = torch.optim.AdamW(groups, lr=cfg.lr)
    sched = get_linear_schedule_with_warmup(opt, int(total * cfg.warmup_ratio), total)
    use_amp = cfg.fp16 and device.type == "cuda"
    scaler = torch.amp.GradScaler("cuda", enabled=use_amp)
    ce_i, ce_s = nn.CrossEntropyLoss(), nn.CrossEntropyLoss(ignore_index=-100)

    history, best_score, best_state, bad = [], -1.0, None, 0
    for epoch in range(1, cfg.epochs + 1):
        model.train()
        random.shuffle(tr)
        t0, run = time.time(), 0.0
        for k in range(0, len(tr), cfg.batch_size):
            b = {key: v.to(device) for key, v in collate(tr[k:k + cfg.batch_size], pad).items()}
            with torch.autocast(device_type=device.type, enabled=use_amp):
                il, sl = model(b["input_ids"], b["attention_mask"])
                loss = ce_i(il.float(), b["intent"]) + cfg.slot_loss_weight * ce_s(
                    sl.float().view(-1, sl.size(-1)), b["slot_labels"].view(-1))
            opt.zero_grad(set_to_none=True)
            scaler.scale(loss).backward()
            scaler.unscale_(opt)
            nn.utils.clip_grad_norm_(model.parameters(), 1.0)
            scaler.step(opt)
            scaler.update()
            sched.step()
            run += loss.item()
        val, _ = evaluate_model(model, tokenizer, cfg, val_rows, device)
        score = val["sentence_acc"] + val["slot_f1"] + val["intent_acc"]
        rec = {"epoch": epoch, "train_loss": round(run / steps_per_epoch, 4), "val_intent_acc": val["intent_acc"],
               "val_slot_f1": val["slot_f1"], "val_sentence_acc": val["sentence_acc"], "sec": round(time.time() - t0, 1)}
        history.append(rec)
        log(rec)
        if score > best_score:
            best_score, bad = score, 0
            best_state = {k: v.detach().cpu().clone() for k, v in model.state_dict().items()}
        else:
            bad += 1
            if bad >= cfg.patience:
                log(f"Dừng sớm ở epoch {epoch} (val không tăng {cfg.patience} epoch).")
                break
    model.load_state_dict(best_state)
    if out_dir:
        save(model, tokenizer, cfg, out_dir, {"history": history})
    return model, tokenizer, {"history": history, "device": str(device)}


# ================================================================ lưu / nạp
def save(model: JointNLU, tokenizer, cfg: TrainConfig, out_dir: str, extra: dict | None = None):
    os.makedirs(out_dir, exist_ok=True)
    model.encoder.save_pretrained(os.path.join(out_dir, "encoder"))
    tokenizer.save_pretrained(os.path.join(out_dir, "encoder"))
    torch.save({"intent_head": model.intent_head.state_dict(), "slot_head": model.slot_head.state_dict()},
               os.path.join(out_dir, "heads.pt"))
    meta = {"intents": INTENTS, "slot_labels": SLOT_LABELS, "config": asdict(cfg), **(extra or {})}
    with open(os.path.join(out_dir, "nlu_config.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)


def save_crf(crf, out_dir: str):
    """Lưu CRF cạnh mô hình PhoBERT: có file crf.pkl thì Predictor lấy slot từ CRF (mô hình lai)."""
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, "crf.pkl"), "wb") as f:
        pickle.dump(crf, f)


class Predictor:
    """Nạp mô hình đã lưu và hiểu 1 câu: trả intent, độ tin cậy, các cụm và giá trị đã chuẩn hóa.
    Mô hình lai: intent lấy từ PhoBERT, slot lấy từ CRF nếu thư mục mô hình có crf.pkl."""

    def __init__(self, model_dir: str, device: str | None = None):
        with open(os.path.join(model_dir, "nlu_config.json"), encoding="utf-8") as f:
            meta = json.load(f)
        if meta["intents"] != INTENTS or meta["slot_labels"] != SLOT_LABELS:
            raise ValueError("Mô hình được huấn luyện với bộ nhãn khác nlu_common.py hiện tại.")
        cfg_dict = {k: v for k, v in meta["config"].items() if k in TrainConfig.__dataclass_fields__}
        self.cfg = TrainConfig(**cfg_dict)
        enc = os.path.join(model_dir, "encoder")
        self.device = torch.device(device or ("cuda" if torch.cuda.is_available() else "cpu"))
        self.tokenizer = AutoTokenizer.from_pretrained(enc)
        self.model = JointNLU(enc, dropout=0.0)
        heads = torch.load(os.path.join(model_dir, "heads.pt"), map_location="cpu")
        self.model.intent_head.load_state_dict(heads["intent_head"])
        self.model.slot_head.load_state_dict(heads["slot_head"])
        self.model.to(self.device).eval()
        self.crf = None
        crf_path = os.path.join(model_dir, "crf.pkl")
        if os.path.exists(crf_path):
            with open(crf_path, "rb") as f:
                self.crf = pickle.load(f)

    def predict(self, text: str, now=None) -> dict:
        from datetime import datetime, timedelta, timezone
        now = now or datetime.now(timezone(timedelta(hours=7)))
        tokens = tokenize(text)[:200]
        if not tokens:
            return {"intent": "out_of_scope", "confidence": 1.0, "slots": [], "parsed": normalize([], now)}
        item = prepare([{"tokens": tokens}], self.tokenizer, self.cfg)[0]
        pi, pp, pt = predict_items(self.model, [item], self.tokenizer.pad_token_id, self.device)
        tags, slot_model = pt[0], "phobert"
        if self.crf is not None:
            from baselines import sent_feats
            tags, slot_model = list(self.crf.predict_single(sent_feats(tokens))), "crf"
        spans = bio_to_spans(tokens, tags)
        return {"intent": INTENTS[pi[0]], "confidence": round(pp[0], 4), "tokens": tokens, "tags": tags,
                "slot_model": slot_model, "slots": spans, "parsed": normalize(spans, now)}
