"""Mô hình đối chứng (không cần GPU) để so với PhoBERT trong báo cáo:
- Intent: TF-IDF (n-gram ký tự + từ) + LinearSVC.
- Slot:   CRF với đặc trưng viết tay (chữ thường, bỏ dấu, là số, hậu tố, từ lân cận).
"""
from __future__ import annotations

from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.pipeline import FeatureUnion, Pipeline
from sklearn.svm import LinearSVC

from nlu_common import fold


def train_intent_svm(rows: list[dict]) -> Pipeline:
    pipe = Pipeline([
        ("feats", FeatureUnion([
            ("char", TfidfVectorizer(analyzer="char_wb", ngram_range=(2, 5), min_df=2, sublinear_tf=True,
                                     preprocessor=lambda s: fold(s))),
            ("word", TfidfVectorizer(analyzer="word", ngram_range=(1, 2), min_df=1, sublinear_tf=True,
                                     token_pattern=r"(?u)\b\w+\b", preprocessor=lambda s: fold(s))),
        ])),
        ("clf", LinearSVC(C=1.0)),
    ])
    pipe.fit([" ".join(r["tokens"]) for r in rows], [r["intent"] for r in rows])
    return pipe


def _word_feats(tokens: list[str], i: int) -> dict:
    w = tokens[i]
    f = fold(w)
    feats = {
        "bias": 1.0, "w": w.lower(), "f": f, "f[-2:]": f[-2:], "f[:2]": f[:2], "isdigit": w.isdigit(),
        "hasdigit": any(c.isdigit() for c in w), "isupper": w.isupper(), "istitle": w.istitle(),
        "digit_h": f[:1].isdigit() and f.rstrip("0123456789:").endswith(("h", "g", "pm", "am")),
        "is_km": f.endswith("km"), "len": min(len(w), 8),
    }
    for off in (-2, -1, 1, 2):
        j = i + off
        if 0 <= j < len(tokens):
            fj = fold(tokens[j])
            feats[f"{off}:f"] = fj
            feats[f"{off}:isdigit"] = tokens[j].isdigit()
        else:
            feats[f"{off}:pad"] = True
    if i > 0:
        feats["bigram-1"] = fold(tokens[i - 1]) + "_" + f
    if i + 1 < len(tokens):
        feats["bigram+1"] = f + "_" + fold(tokens[i + 1])
    return feats


def sent_feats(tokens: list[str]) -> list[dict]:
    return [_word_feats(tokens, i) for i in range(len(tokens))]


def train_slot_crf(rows: list[dict], max_iter: int = 150):
    import sklearn_crfsuite
    crf = sklearn_crfsuite.CRF(algorithm="lbfgs", c1=0.1, c2=0.1, max_iterations=max_iter,
                               all_possible_transitions=True)
    crf.fit([sent_feats(r["tokens"]) for r in rows], [r["tags"] for r in rows])
    return crf


def predict_baseline(svm, crf, rows: list[dict]) -> tuple[list[str], list[list[str]]]:
    intents = list(svm.predict([" ".join(r["tokens"]) for r in rows]))
    tags = crf.predict([sent_feats(r["tokens"]) for r in rows])
    return intents, [list(t) for t in tags]
