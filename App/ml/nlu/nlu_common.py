"""Phần dùng chung (không cần torch) cho bộ hiểu tin nhắn OA Sun Sport.

- Tách token, đọc nhãn dạng markup "[loại: cụm từ]", chuyển sang nhãn BIO.
- Giải mã BIO thành các cụm (span).
- Chuẩn hóa cụm thành giá trị mà backend dùng: sport/date/hour/radius_km (giống ParsedQuery),
  thêm any_time, near, people, duration_min.
"""
from __future__ import annotations

import re
import unicodedata
from datetime import date, datetime, timedelta

# ---------------------------------------------------------------- nhãn
INTENTS = [
    "find_court",      # tìm / đặt sân (kể cả tin bổ sung như "cầu lông", "7h tối mai")
    "ask_price",       # hỏi giá
    "my_bookings",     # xem lịch đã đặt
    "cancel_booking",  # hủy / hoàn tiền
    "find_players",    # tìm người, ghép kèo
    "ask_weather",     # hỏi thời tiết / nên chơi sân trong nhà, mái che hay ngoài trời
    "greeting",        # chào, cảm ơn
    "reset",           # làm lại từ đầu
    "out_of_scope",    # ngoài phạm vi (hỏi chuyện khác, mua đồ, lỗi app...)
]
SLOT_TYPES = ["sport", "date", "time", "radius", "duration", "people", "other_sport"]
# other_sport: môn Sun Sport KHÔNG có (bóng đá, bóng chuyền, bóng rổ...) -> backend trả lời "chỉ có 4 môn".
SLOT_LABELS = ["O"] + [f"{p}-{t}" for t in SLOT_TYPES for p in ("B", "I")]

MAX_DAYS_AHEAD = 30  # khớp tinh thần BookingRules.MaxDaysAhead; backend vẫn kiểm tra lại

# ---------------------------------------------------------------- văn bản
TOKEN_RE = re.compile(r"\w+(?:[.:/\-]\w+)*|[^\w\s]", re.UNICODE)
MARKUP_RE = re.compile(r"\[(\w+)\s*:\s*([^\]]+?)\s*\]")


def nfc(text: str) -> str:
    return unicodedata.normalize("NFC", text)


def tokenize(text: str) -> list[str]:
    """Tách theo khoảng trắng và dấu câu; giữ nguyên '19:30', '20/12', 'q.7', '3km', '17h-19h'."""
    return TOKEN_RE.findall(nfc(text))


def fold(text: str) -> str:
    """Bỏ dấu tiếng Việt và viết thường: 'Cầu Lông' -> 'cau long'."""
    s = nfc(text).lower().replace("đ", "d")
    s = unicodedata.normalize("NFD", s)
    return "".join(c for c in s if unicodedata.category(c) != "Mn")


def parse_markup(line: str) -> tuple[list[str], list[str]]:
    """'đặt sân [sport: cầu lông] [date: mai]' -> tokens + nhãn BIO."""
    tokens, tags, pos = [], [], 0
    for m in MARKUP_RE.finditer(line):
        for t in tokenize(line[pos:m.start()]):
            tokens.append(t)
            tags.append("O")
        slot = m.group(1).lower()
        if slot not in SLOT_TYPES:
            raise ValueError(f"Loại nhãn lạ '{slot}' trong: {line}")
        for i, t in enumerate(tokenize(m.group(2))):
            tokens.append(t)
            tags.append(("B-" if i == 0 else "I-") + slot)
        pos = m.end()
    for t in tokenize(line[pos:]):
        tokens.append(t)
        tags.append("O")
    return tokens, tags


def bio_to_spans(tokens: list[str], tags: list[str]) -> list[dict]:
    """Ghép nhãn BIO thành cụm; I- đứng một mình được coi như B-."""
    spans, cur = [], None
    for i, (tok, tag) in enumerate(zip(tokens, tags)):
        if tag == "O":
            cur = None
            continue
        prefix, typ = tag.split("-", 1)
        if prefix == "I" and cur is not None and cur["type"] == typ:
            cur["tokens"].append(tok)
            cur["end"] = i + 1
        else:
            cur = {"type": typ, "tokens": [tok], "start": i, "end": i + 1}
            spans.append(cur)
    for s in spans:
        s["text"] = " ".join(s.pop("tokens"))
    return spans


# ---------------------------------------------------------------- chuẩn hóa
NUM_WORDS = {"mot": 1, "hai": 2, "ba": 3, "bon": 4, "tu": 4, "nam": 5, "sau": 6, "bay": 7,
             "tam": 8, "chin": 9, "muoi": 10, "muoi mot": 11, "muoi hai": 12}

SPORT_SYNONYMS = [
    ("table_tennis", ["bong ban", "ping pong", "pingpong", "table tennis", "bongban"]),
    ("pickleball", ["pickleball", "pickle", "pick", "pikleball", "pickerball", "pickel"]),
    ("badminton", ["cau long", "badminton", "cau", "caulong", "bad"]),
    ("tennis", ["tennis", "quan vot", "ten nit", "tenis", "tenit", "tennit"]),
]
WEEKDAYS = {"2": 0, "hai": 0, "3": 1, "ba": 1, "4": 2, "tu": 2, "5": 3, "nam": 3,
            "6": 4, "sau": 4, "7": 5, "bay": 5}
PART_OF_DAY = [("toi", 19), ("dem", 21), ("chieu", 16), ("trua", 12), ("sang", 7)]
ANY_TIME = ["nao cung duoc", "bat ky", "bat ki", "gio nao cung", "luc nao cung", "khung nao cung", "tuy"]


def _first_number(s: str) -> float | None:
    m = re.search(r"\d+(?:[.,]\d+)?", s)
    if m:
        return float(m.group(0).replace(",", "."))
    for w, n in sorted(NUM_WORDS.items(), key=lambda x: -len(x[0])):
        if re.search(rf"\b{w}\b", s):
            return float(n)
    return None


def norm_sport(text: str) -> str | None:
    s = fold(text)
    for code, words in SPORT_SYNONYMS:
        if any(re.search(rf"\b{re.escape(w)}\b", s) for w in words):
            return code
    return None


def norm_date(text: str, today: date) -> date | None:
    s = fold(text)
    m = re.search(r"(\d{1,2})\s*[/\-.]\s*(\d{1,2})", s)
    if m:
        try:
            d = date(today.year, int(m.group(2)), int(m.group(1)))
            return d if d >= today else date(today.year + 1, d.month, d.day)
        except ValueError:
            return None
    m = re.search(r"ngay (\d{1,2})\b", s)
    if m:
        day = int(m.group(1))
        for add in (0, 1):
            y, mo = today.year, today.month + add
            if mo > 12:
                y, mo = y + 1, 1
            try:
                d = date(y, mo, day)
            except ValueError:
                continue
            if d >= today:
                return d
        return None
    if re.search(r"\b(mot|ngay kia|kia)\b", s):
        return today + timedelta(days=2)
    if re.search(r"\bmai\b", s):
        return today + timedelta(days=1)
    if re.search(r"\bhom nay\b", s):
        return today
    next_week = 7 if re.search(r"tuan (sau|toi)", s) else 0
    target = None
    if re.search(r"\b(chu nhat|cn)\b", s):
        target = 6
    else:
        m = re.search(r"\b(?:thu|t)\s*(2|3|4|5|6|7|hai|ba|tu|nam|sau|bay)\b", s)
        if m:
            target = WEEKDAYS[m.group(1)]
    if target is None and "cuoi tuan" in s:
        target = 5 if today.weekday() != 6 else 6
    if target is None:
        return today if re.search(r"\bnay\b", s) else None
    if next_week:
        monday_next = today + timedelta(days=7 - today.weekday())
        return monday_next + timedelta(days=target)
    return today + timedelta(days=(target - today.weekday()) % 7)


def norm_time(text: str) -> tuple[int | None, int, bool]:
    """Trả (giờ, phút, any_time). '7h tối' -> 19; 'chiều' -> 16; '17h-19h' lấy giờ bắt đầu."""
    s = fold(text)
    if any(w in s for w in ANY_TIME):
        return None, 0, True
    pod = next((h for w, h in PART_OF_DAY if re.search(rf"\b{w}\b", s)), None)
    evening = pod in (16, 19, 21) or re.search(r"(\d|\b)pm\b", s) is not None
    m = re.search(r"(\d{1,2})\s*(?:h|g|gio|:)?\s*(\d{2})?", s)
    hour = minute = None
    if m:
        hour = int(m.group(1))
        minute = int(m.group(2)) if m.group(2) else 0
    else:
        n = _first_number(s)
        if n is not None:
            hour, minute = int(n), 0
    if hour is None:
        return pod, 0, False
    if "ruoi" in s:
        minute = 30
    if evening and 1 <= hour <= 11:
        hour += 12
    elif pod == 12 and 1 <= hour <= 2:
        hour += 12
    if not (0 <= hour <= 23 and 0 <= minute <= 59):
        return None, 0, False
    return hour, minute, False


def norm_radius(text: str) -> tuple[float | None, bool]:
    """'trong 3km', 'bán kính 5', 'quanh 2 cây số' -> số km; 'gần đây', 'gần quận 7' -> chỉ biết là muốn gần."""
    s = fold(text)
    m = re.search(r"(\d+(?:[.,]\d+)?)\s*(?:km|ki lo|kilomet|cay)", s) or re.search(r"ban kinh\s*(\d+(?:[.,]\d+)?)", s)
    if m:
        n = float(m.group(1).replace(",", "."))
        if 0.5 <= n <= 50:
            return round(n, 1), True
    return None, True


OTHER_SPORT_NAMES = [("bong da mini", "bóng đá mini"), ("bong da", "bóng đá"), ("da banh", "bóng đá"),
                     ("da bong", "bóng đá"), ("bong chuyen", "bóng chuyền"), ("bong ro", "bóng rổ"), ("futsal", "futsal"),
                     ("golf", "golf"), ("squash", "squash"), ("bi a", "bi-a"), ("bida", "bi-a"), ("boi", "bơi")]


def norm_other_sport(text: str) -> str:
    """'Bong Da' -> 'bóng đá' để OA trả lời có dấu; môn lạ thì giữ nguyên chữ khách gõ."""
    s = fold(text).replace("-", " ")
    for key, name in OTHER_SPORT_NAMES:
        if re.search(rf"\b{key}\b", s):
            return name
    return nfc(text).lower()


def norm_people(text: str) -> int | None:
    n = _first_number(fold(text))
    if n is None and re.search(r"\bdoi\b", fold(text)):
        return 2
    return int(n) if n is not None and 1 <= n <= 30 else None


def norm_duration(text: str) -> int | None:
    s = fold(text)
    hours = re.search(r"(\d+(?:[.,]\d+)?|\w+)\s*(?:tieng|gio|h)\b", s)
    mins = re.search(r"(\d+)\s*(?:phut|p)\b", s)
    total = 0.0
    if hours:
        v = hours.group(1).replace(",", ".")
        num = float(v) if re.fullmatch(r"\d+(?:\.\d+)?", v) else NUM_WORDS.get(v)
        if num is None:
            return None
        total += num * 60
    if mins:
        total += int(mins.group(1))
    if "ruoi" in s:
        total += 30
    return int(total) if 15 <= total <= 600 else None


def normalize(spans: list[dict], now: datetime) -> dict:
    """Cụm đã nhận diện -> giá trị dùng được. Trường nào không hiểu thì None (backend kiểm tra lại)."""
    today = now.date()
    out = {"sport": None, "other_sport": None, "date": None, "hour": None, "time": None, "any_time": False,
           "radius_km": None, "near": False, "people": None, "duration_min": None}
    # Giờ có thể bị tách thành nhiều cụm ("tối nay 8h" -> "tối" + "8h"): gộp lại rồi mới hiểu.
    times = [sp["text"] for sp in spans if sp["type"] == "time"]
    if times:
        h, mi, anyt = norm_time(" ".join(times))
        out["any_time"] = anyt
        if h is not None:
            out["hour"], out["time"] = h, f"{h:02d}:{mi:02d}"
    for sp in spans:
        t, text = sp["type"], sp["text"]
        if t == "sport" and out["sport"] is None:
            out["sport"] = norm_sport(text)
        elif t == "date" and out["date"] is None:
            d = norm_date(text, today)
            if d is not None and today <= d <= today + timedelta(days=MAX_DAYS_AHEAD):
                out["date"] = d.isoformat()
        elif t == "radius" and out["radius_km"] is None:
            out["radius_km"], out["near"] = norm_radius(text)
        elif t == "other_sport" and out["other_sport"] is None:
            out["other_sport"] = norm_other_sport(text)
        elif t == "people" and out["people"] is None:
            out["people"] = norm_people(text)
        elif t == "duration" and out["duration_min"] is None:
            out["duration_min"] = norm_duration(text)
    return out


def read_markup_file(path: str) -> list[dict]:
    """Đọc file 'intent<TAB>câu có markup'; bỏ dòng trống và dòng bắt đầu bằng #."""
    rows = []
    with open(path, encoding="utf-8") as f:
        for no, line in enumerate(f, 1):
            line = line.rstrip("\n")
            if not line.strip() or line.lstrip().startswith("#"):
                continue
            intent, _, sent = line.partition("\t")
            intent = intent.strip()
            if intent not in INTENTS:
                raise ValueError(f"Dòng {no}: intent lạ '{intent}'")
            tokens, tags = parse_markup(sent.strip())
            rows.append({"text": MARKUP_RE.sub(lambda m: m.group(2), sent.strip()),
                         "tokens": tokens, "tags": tags, "intent": intent})
    return rows
