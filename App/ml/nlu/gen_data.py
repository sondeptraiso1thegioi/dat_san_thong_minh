"""Sinh dữ liệu huấn luyện cho bộ hiểu tin nhắn OA Sun Sport.

Cách làm: mẫu câu (template) + từ điển giá trị cho từng loại nhãn + biến đổi kiểu người Việt gõ chat
(bỏ dấu, viết tắt, gõ sai, viết hoa lộn xộn). Một phần mẫu câu được GIỮ RIÊNG cho tập test để đo
khả năng hiểu cách nói chưa từng thấy (không chỉ học thuộc mẫu).

Chạy:  python gen_data.py --out data --per-template 40 --seed 42
Ra:    data/train.jsonl, data/val.jsonl, data/test_template.jsonl, data/stats.json
"""
from __future__ import annotations

import argparse
import json
import os
import random
import re
from collections import Counter

from nlu_common import INTENTS, fold, parse_markup

# ================================================================ giá trị cho từng nhãn
SPORT = {
    "badminton": ["cầu lông", "cầu lông", "cầu lông", "cầu", "badminton", "cau long", "Cầu Lông"],
    "tennis": ["tennis", "tennis", "quần vợt", "ten nít", "tenis", "Tennis"],
    "pickleball": ["pickleball", "pickleball", "pickle ball", "pickle", "pick", "pikleball", "Pickleball"],
    "table_tennis": ["bóng bàn", "bóng bàn", "ping pong", "pingpong", "table tennis", "bong ban"],
}
# Môn Sun Sport KHÔNG có: gán nhãn other_sport để backend trả lời "hiện chỉ có 4 môn".
OTHER_SPORTS = ["bóng đá", "bóng đá", "đá banh", "đá bóng", "bóng chuyền", "bóng rổ", "golf", "futsal",
                "bóng đá mini", "squash", "bi-a", "bơi", "Bóng Đá", "bong da", "bong chuyen"]

DATE = ["hôm nay", "nay", "ngày mai", "mai", "mai", "mốt", "ngày mốt", "ngày kia",
        "thứ 2", "thứ 3", "thứ 4", "thứ 5", "thứ 6", "thứ 7", "thứ 7", "thứ hai", "thứ ba", "thứ tư",
        "thứ năm", "thứ sáu", "thứ bảy", "t7", "t2", "t6", "chủ nhật", "chủ nhật", "cn",
        "cuối tuần", "cuối tuần này", "thứ 7 tuần sau", "chủ nhật tuần sau", "tuần sau thứ 3"]
POD = ["sáng", "trưa", "chiều", "tối", "tối", "buổi tối", "buổi chiều", "buổi sáng", "đêm"]
ANY_TIME = ["giờ nào cũng được", "lúc nào cũng được", "khung nào cũng được", "giờ nào cũng ok", "bất kỳ giờ nào"]


def rand_date(r: random.Random) -> str:
    if r.random() < 0.18:
        d, m = r.randint(1, 28), r.randint(1, 12)
        return r.choice([f"{d}/{m}", f"{d:02d}/{m:02d}", f"ngày {d}/{m}", f"ngày {d}", f"{d}-{m}"])
    return r.choice(DATE)


def rand_hour(r: random.Random) -> str:
    """Giờ cụ thể (đi được sau 'lúc', 'tầm')."""
    h = r.choice([5, 6, 7, 8, 9, 10, 14, 15, 16, 17, 18, 19, 20, 21])
    h12 = h - 12 if h > 12 else h
    mm = r.choice(["00", "30", "15", "45"])
    pod = "sáng" if h < 11 else ("chiều" if h < 18 else "tối")
    forms = [f"{h}h", f"{h}h", f"{h12}h", f"{h}h{mm}", f"{h}:{mm}", f"{h} giờ", f"{h12} giờ",
             f"{h12}h {pod}", f"{h12} giờ {pod}", f"{h12}h{mm} {pod}", f"{h12} rưỡi {pod}", f"{h12}h rưỡi",
             f"{pod} {h12}h", f"{h12}g", f"{h12}pm" if h > 12 else f"{h}am",
             f"{h}h-{h + 1}h" if h < 23 else f"{h}h", f"từ {h}h đến {min(h + 2, 23)}h",
             f"{h12} đến {h12 + 1} giờ {pod}"]
    return r.choice(forms)


def rand_time(r: random.Random) -> str:
    x = r.random()
    if x < 0.62:
        return rand_hour(r)
    if x < 0.9:
        return r.choice(POD)
    return r.choice(ANY_TIME)


def rand_radius(r: random.Random) -> str:
    k = r.choice(["1", "2", "3", "3", "5", "5", "7", "10", "1.5", "2,5", "15"])
    forms = [f"trong {k}km", f"trong {k} km", f"bán kính {k}km", f"quanh {k} cây số", f"dưới {k}km",
             f"cách không quá {k}km", f"trong vòng {k} km", f"{k}km đổ lại",
             "gần đây", "gần nhà", "quanh đây", "gần mình", "gần nhất", "gần chỗ mình"]
    return r.choice(forms)


NUM_TEXT = {1: "một", 2: "hai", 3: "ba", 4: "bốn", 5: "năm", 6: "sáu"}


def rand_people(r: random.Random) -> str:
    n = r.choice([1, 2, 2, 3, 4, 4, 5, 6, 8])
    num = NUM_TEXT.get(n, str(n)) if r.random() < 0.25 else str(n)
    return r.choice([f"{num} người", f"{num} người", f"{num} ng", f"{num} đứa", f"{num} bạn", f"{num} slot",
                     f"{num} thành viên", f"{num} người nữa"])


def rand_duration(r: random.Random) -> str:
    return r.choice(["1 tiếng", "2 tiếng", "2 tiếng", "3 tiếng", "1 tiếng rưỡi", "90 phút", "60 phút",
                     "2 giờ đồng hồ", "1 tiếng 30 phút", "một tiếng", "hai tiếng", "1.5 tiếng", "120 phút",
                     "2 tiếng rưỡi", "45 phút"])


FILLERS = {
    "pre": ["", "", "", "", "ad ơi ", "shop ơi ", "em ơi ", "anh ơi ", "chị ơi ", "bạn ơi ", "alo ", "cho hỏi ",
            "hello ", "chào shop, ", "Sun Sport ơi ", "ê "],
    "suf": ["", "", "", "", " nhé", " nha", " ạ", " với", " đi", " không", " ko", "?", " vậy", " được không",
            " giúp mình", " nhé ad", " nhỉ", " !"],
    "me": ["mình", "mình", "em", "tôi", "tui", "anh", "chị", "bọn mình", "nhóm mình", "tụi mình", "tao"],
    "want": ["muốn", "cần", "định", "tính", "muốn", "đang cần"],
    "book": ["đặt", "book", "thuê", "đặt", "giữ", "tìm"],
    "court": ["sân", "sân", "sân", "1 sân", "một sân", "chỗ"],
}

SLOT_FUNCS = {
    "sport": lambda r: r.choice(SPORT[r.choice(list(SPORT))]),
    "date": rand_date,
    "time": rand_time,
    "hour": rand_hour,
    "radius": rand_radius,
    "people": rand_people,
    "duration": rand_duration,
    "other_sport": lambda r: r.choice(OTHER_SPORTS),
}
SLOT_OF = {"hour": "time"}  # {hour} cũng là nhãn time

# ================================================================ mẫu câu
# {sport} {date} {time} {hour} {radius} {people} {duration}: nhãn; {pre} {suf} {me} {want} {book} {court}: từ đệm.
TEMPLATES: dict[str, list[str]] = {
    "find_court": [
        "{pre}{me} {want} {book} {court} {sport} {date} lúc {hour}{suf}",
        "{pre}{book} {court} {sport} {time} {date}{suf}",
        "{pre}{date} {time} còn sân {sport} không{suf}",
        "{pre}còn sân {sport} trống {date} {time} không",
        "{pre}{me} {want} chơi {sport} {date} tầm {hour}{suf}",
        "{pre}tìm sân {sport} {radius} {date}{suf}",
        "{pre}có sân {sport} nào {radius} không{suf}",
        "{pre}{sport} {date} {time} {radius}",
        "{pre}{me} {want} đánh {sport} {time} {date} {radius}{suf}",
        "{date} {time} đánh {sport}{suf}",
        "{pre}{book} giúp {me} sân {sport} {date} khoảng {hour}, {duration}{suf}",
        "{pre}{date} {me} rảnh {time}, kiếm sân {sport} {radius} được không",
        "{pre}sân {sport} {date} {time} còn trống không{suf}",
        "{pre}cho {me} 1 sân {sport} {time} {date}{suf}",
        "{pre}{me} {want} thuê sân {sport} {duration} {date} {time}",
        "{pre}nhóm {people} {want} chơi {sport} {date} {time}{suf}",
        "{pre}{people} chơi {sport} {date} lúc {hour} thì đặt sân nào{suf}",
        "{pre}kiếm giùm {me} sân {sport} {radius}{suf}",
        "{pre}sân {sport} {radius} {date} còn chỗ không",
        "{pre}{time} {date} có chỗ đánh {sport} không{suf}",
        "{pre}{me} ở [radius: gần đây] muốn chơi {sport}, {date} {time}",
        "{pre}đặt sân {sport}{suf}",
        "{pre}{me} {want} chơi {sport}{suf}",
        "{pre}tìm sân trống {date} {time}{suf}",
        "{pre}{date} {time} còn sân trống không{suf}",
        "{pre}có sân nào trống {time} {date} không",
        "{pre}{book} sân {date} lúc {hour}{suf}",
        "{pre}gợi ý sân {sport} {radius} cho {me}{suf}",
        "{pre}{sport} {time}",
        "{sport}{suf}",
        "{sport}",
        "{date} {time}{suf}",
        "{time} {date}",
        "{date}{suf}",
        "{hour}{suf}",
        "{time}{suf}",
        "{date} lúc {hour}",
        "{radius} thôi{suf}",
        "{radius}",
        "chơi {sport} nhé",
        "đổi sang {sport}{suf}",
        "thôi đổi qua {date} {time} đi",
        "{hour} cũng được",
        "ok {date} {time}",
        "môn {sport}{suf}",
        "{pre}{me} chơi {sport}, {date}, {time}, {radius}",
        "{pre}{date} {me} {want} đánh {sport} {duration} từ {hour}{suf}",
        "{pre}lịch trống sân {sport} {date}{suf}",
        "{pre}xem sân {sport} trống {date}{suf}",
        "{pre}{me} {want} {book} sân {sport} cho {people} {date} {time}{suf}",
        "{pre}hỏi chút {date} {time} sân {sport} còn không",
        "{pre}{me} mới tập {sport}, {date} {time} có sân nào {radius} không",
        "{pre}[time: tối] [date: nay] còn sân {sport} không{suf}",
        "{pre}[date: mai] {me} {want} đánh {sport} lúc {hour}",
        "{pre}[time: sáng] [date: mai] {me} {want} đánh {sport}",
        "{pre}[time: chiều] [date: nay] {radius} có sân {sport} trống không",
        "{pre}[time: tối] [date: mai] chơi {sport} {radius}{suf}",
        "{pre}[time: chiều] {date} {me} rảnh, đặt sân {sport} giúp",
        "{pre}{me} {want} chơi {sport} {date}, [time: giờ nào cũng được]",
        "{pre}{book} {court} {sport} {date} {time} {radius} {duration}{suf}",
        "{pre}lên kèo {sport} {date} {time}, tìm sân giúp {me}",
        # môn không hỗ trợ: vẫn là ý định tìm sân, nhãn other_sport cho backend biết để từ chối khéo
        "{pre}{book} sân {other_sport} {date} {time}{suf}",
        "{pre}có sân {other_sport} {radius} không{suf}",
        "{pre}{me} {want} chơi {other_sport} {date}{suf}",
        "{pre}{date} {time} còn sân {other_sport} không",
        "{pre}tìm sân {other_sport} cho {people} {date}",
        "{pre}bên mình có sân {other_sport} không{suf}",
        "{other_sport}{suf}",
        "{pre}nhóm {me} {want} đá {other_sport} {time} {date}",
    ],
    "ask_price": [
        "{pre}giá sân {sport} bao nhiêu{suf}",
        "{pre}sân {sport} {date} {time} giá bao nhiêu",
        "{pre}thuê sân {sport} {duration} hết bao nhiêu tiền{suf}",
        "{pre}bảng giá sân {sport}{suf}",
        "{pre}1 giờ sân {sport} bao nhiêu tiền",
        "{pre}giá thuê sân {time} có đắt hơn không{suf}",
        "{pre}sân {sport} {radius} giá thế nào{suf}",
        "{pre}giờ cao điểm {sport} bao nhiêu 1 tiếng",
        "{pre}{date} {time} thuê sân {sport} mất bao nhiêu",
        "{pre}chơi {sport} {duration} thì giá sao{suf}",
        "{pre}cho {me} xin giá sân{suf}",
        "{pre}sân bao nhiêu tiền 1 giờ vậy",
        "{pre}giá sân {sport} {time} thế nào",
        "{pre}{people} chơi {sport} {duration} chia ra mỗi người bao nhiêu",
        "{pre}có sân {sport} nào rẻ {radius} không{suf}",
        "{pre}sân {sport} giá mềm nhất là bao nhiêu",
        "{pre}phí thuê sân {sport} {date} là bao nhiêu{suf}",
        "bao nhiêu tiền vậy{suf}",
        "{pre}giá cả sao{suf}",
        "{pre}giá sân {other_sport} bao nhiêu{suf}",
    ],
    "my_bookings": [
        "{pre}xem lịch đặt sân của {me}{suf}",
        "{pre}{me} đã đặt sân nào {date}{suf}",
        "{pre}kiểm tra đơn đặt sân giúp {me}{suf}",
        "{pre}lịch chơi {date} của {me} thế nào",
        "{pre}{me} đặt sân {sport} {date} rồi đúng không{suf}",
        "{pre}xem lại đơn {me} vừa đặt{suf}",
        "{pre}đơn đặt sân {time} {date} của {me} thanh toán chưa",
        "{pre}{me} có lịch đặt sân nào sắp tới không",
        "{pre}sân {me} đặt {date} ở đâu vậy",
        "{pre}lịch sử đặt sân của {me}{suf}",
        "{pre}cho {me} xem các sân đã đặt{suf}",
        "{pre}{me} đặt rồi mà chưa thấy xác nhận{suf}",
        "{pre}đơn của {me} đang ở trạng thái gì",
        "{pre}{me} quên mất đặt sân {sport} lúc mấy giờ {date}",
        "{pre}tra cứu đơn đặt sân{suf}",
        "đơn của {me} đâu{suf}",
    ],
    "cancel_booking": [
        "{pre}hủy sân {date} {time} giúp {me}{suf}",
        "{pre}{me} muốn hủy đơn đặt sân {sport}{suf}",
        "{pre}{me} bận rồi, hủy sân {date} nhé",
        "{pre}hủy đặt sân thì có được hoàn tiền không{suf}",
        "{pre}làm sao để hủy sân đã đặt{suf}",
        "{pre}{me} {want} hủy lịch {sport} {date} lúc {hour}",
        "{pre}hoàn tiền đơn {date} cho {me}{suf}",
        "{pre}cancel sân {date} giúp {me}",
        "{pre}hủy giúp {me} cái đơn {time} {date}",
        "{pre}{date} trời mưa, {me} muốn hủy sân {sport}{suf}",
        "{pre}hủy trước mấy tiếng thì được hoàn tiền",
        "{pre}{me} lỡ đặt nhầm giờ, hủy đơn đó đi{suf}",
        "{pre}không đi được nữa, hủy sân giúp {me}",
        "{pre}bỏ đơn đặt sân {sport} {date}{suf}",
        "{pre}{me} muốn hủy và lấy lại tiền{suf}",
        "hủy đơn{suf}",
    ],
    "find_players": [
        "{pre}{date} {time} thiếu {people} đánh {sport}{suf}",
        "{pre}tìm người đánh {sport} cùng {me}{suf}",
        "{pre}có ai ghép kèo {sport} {date} không",
        "{pre}cần thêm {people} chơi {sport} {radius}{suf}",
        "{pre}{me} chơi một mình, muốn ghép kèo {sport} {date} {time}",
        "{pre}kèo {sport} {date} {time} còn thiếu {people}, ai vào không",
        "{pre}tuyển {people} đánh {sport} trình trung bình {date}{suf}",
        "{pre}{me} {want} tìm bạn đánh {sport} {radius}{suf}",
        "{pre}ghép đôi {sport} {date} lúc {hour}{suf}",
        "{pre}nhóm {me} thiếu {people} {sport}, {date} {time}",
        "{pre}có kèo {sport} nào đang thiếu người không{suf}",
        "{pre}{me} muốn vào kèo {sport} {time} {date}",
        "{pre}tìm đồng đội chơi {sport} {date}{suf}",
        "{pre}ai rảnh {date} {time} đánh {sport} với {me} không",
        "{pre}lập kèo {sport} {date}, cần {people}{suf}",
        "{pre}ghép trận {sport} giúp {me}{suf}",
        "{pre}{me} cần người đánh đôi {sport} {date} {time}{suf}",
    ],
    "ask_weather": [
        "{pre}thời tiết {date} thế nào{suf}",
        "{pre}{date} {time} có mưa không{suf}",
        "{pre}{date} trời mưa thì nên đánh sân nào{suf}",
        "{pre}{date} nắng quá nên chọn sân trong nhà hay ngoài trời",
        "{pre}{date} {time} nên chơi sân ngoài trời hay trong nhà{suf}",
        "{pre}thời tiết {date} {time} đánh {sport} sân ngoài trời được không",
        "{pre}dự báo thời tiết {date}{suf}",
        "{pre}{date} có mưa không để {me} đặt sân {sport}",
        "{pre}trời {date} có nóng không{suf}",
        "{pre}{time} {date} gió có to không, đánh {sport} ngoài trời ổn không",
        "{pre}nên chọn sân mái che hay ngoài trời {date}{suf}",
        "{pre}{date} mưa {me} {want} chơi {sport} thì sân nào hợp",
        "{pre}tư vấn giúp {me} {date} {time} nên đánh sân nào{suf}",
        "{pre}thời tiết {time} {date} ra sao, có nên đánh {sport} không",
        "{pre}{date} trời đẹp không{suf}",
        "{pre}{date} {radius} có mưa không",
        "{pre}nắng nóng {date} chơi {sport} ở đâu cho mát",
        "{pre}[date: hôm nay] trời thế nào{suf}",
        "{pre}[time: tối] [date: nay] có mưa không, {me} định đánh {sport}",
        "{pre}{date} mưa to không, có nên đặt sân ngoài trời",
        "{pre}theo thời tiết thì {date} nên chọn loại sân nào{suf}",
        "thời tiết sao{suf}",
        "có mưa không{suf}",
        "nên đánh sân nào{suf}",
        "{pre}{date} {time} trời có nắng gắt không",
        "{pre}{me} sợ mưa, {date} nên đặt sân gì{suf}",
    ],
    "greeting": [
        "{pre}chào shop", "chào {me}", "hello{suf}", "hi", "hi ad", "alo", "alo alo", "xin chào{suf}",
        "cảm ơn{suf}", "cảm ơn nhiều nhé", "ok cảm ơn", "thanks", "tks ad", "oke",
        "ok", "ừ", "dạ vâng", "được rồi cảm ơn nhé", "cám ơn shop", "chào bạn, bạn khỏe không",
        "có ai ở đó không", "ad ơi", "shop ơi", "hey", "good morning", "ok nhé", "tuyệt vời cảm ơn",
        "chào {me} nha",
    ],
    "reset": [
        "làm lại", "làm lại từ đầu{suf}", "bắt đầu lại{suf}", "xóa yêu cầu{suf}", "hủy yêu cầu vừa rồi",
        "thôi tìm lại từ đầu", "reset", "reset giúp {me}", "{me} muốn tìm lại từ đầu{suf}", "nhập lại{suf}",
        "bỏ hết đi tìm lại", "xóa hết đi làm lại", "{pre}cho {me} làm lại yêu cầu", "lại từ đầu đi",
        "quay lại từ đầu", "thôi bỏ đi tìm cái khác",
    ],
    "out_of_scope": [
        "{pre}shop có bán vợt không{suf}",
        "{pre}bán giày cầu lông không",
        "{pre}kể chuyện cười đi",
        "{pre}tuyển nhân viên không{suf}",
        "{pre}mấy giờ rồi",
        "{pre}học bơi ở đâu{suf}",
        "{pre}đặt vé xem phim {date}{suf}",
        "{pre}xem {other_sport} ở đâu{suf}",
        "{pre}đội {other_sport} nào mạnh nhất",
        "{pre}hướng dẫn {me} cách đánh {sport} hay hơn",
        "{pre}luật chơi {sport} là gì{suf}",
        "{pre}vợt {sport} nào tốt{suf}",
        "{pre}giải {sport} thế giới ai vô địch",
        "{pre}nhà hàng nào ngon {radius}",
        "{pre}cho {me} số điện thoại tổng đài",
        "{pre}app bị lỗi không đăng nhập được{suf}",
        "{pre}quên mật khẩu thì làm sao",
        "{pre}{me} buồn quá",
        "{pre}bạn là ai",
        "{pre}giải toán giúp {me}",
        "{pre}dịch câu này sang tiếng anh",
        "{pre}tỉ số trận bóng tối qua",
        "{pre}thuê huấn luyện viên {sport} được không",
        "{pre}mua bóng tennis ở đâu",
        "{pre}hôm qua {me} đi chơi vui lắm",
        "asdfgh", "???", "😀", "...", "test", "123",
    ],
}

# Mẫu giữ riêng cho test_template: chọn ngẫu nhiên ~15% mỗi intent (cố định theo seed).
HOLDOUT_RATIO = 0.15

# ================================================================ biến đổi kiểu gõ chat
TEEN = {
    "không": ["ko", "k", "hông", "khum", "kh"], "được": ["dc", "đc", "đk", "dk"], "người": ["ng"],
    "mình": ["mk", "mik", "m"], "muốn": ["mún"], "với": ["vs", "zới"], "gì": ["j"], "biết": ["bít"],
    "rồi": ["r", "rùi"], "nhé": ["nhe", "nhá", "nhen"], "vậy": ["vậy", "z", "zậy", "v"], "anh": ["a"],
    "em": ["e"], "chị": ["c"], "bạn": ["b"], "thế": ["thía"], "giờ": ["h"], "ơi": ["ơiii", "oi"],
    "cảm": ["cám"], "ơn": ["ơn"], "sân": ["sân"], "giúp": ["giùm", "dùm"], "trống": ["trống"],
    "tối": ["tối"], "nào": ["nào", "nàoo"], "đi": ["đii"],
}


def strip_tone(token: str) -> str:
    out = fold(token)
    return out if token.islower() or not token[:1].isupper() else out.capitalize()


def typo(token: str, r: random.Random) -> str:
    if len(token) < 4 or not token.isalpha():
        return token
    i = r.randrange(len(token) - 1)
    op = r.random()
    if op < 0.35:
        return token[:i] + token[i + 1:]                       # mất 1 chữ
    if op < 0.7:
        return token[:i] + token[i + 1] + token[i] + token[i + 2:]  # đảo 2 chữ
    return token[:i] + token[i] + token[i:]                    # lặp 1 chữ


def augment(tokens: list[str], r: random.Random) -> tuple[list[str], str, list[int] | None]:
    """Biến đổi từng token, giữ nguyên số token để nhãn BIO vẫn khớp."""
    kinds = []
    out = list(tokens)
    if r.random() < 0.3:
        out = [strip_tone(t) for t in out]
        kinds.append("nodiac")
    if r.random() < 0.35:
        out = [r.choice(TEEN[t.lower()]) if t.lower() in TEEN and r.random() < 0.6 else t for t in out]
        kinds.append("teen")
    if r.random() < 0.2:
        out = [typo(t, r) if r.random() < 0.12 else t for t in out]
        kinds.append("typo")
    x = r.random()
    if x < 0.15:
        out = [t.lower() for t in out]
    elif x < 0.22 and out:
        out[0] = out[0][:1].upper() + out[0][1:]
    elif x < 0.24:
        out = [t.upper() for t in out]
    if r.random() < 0.3:
        keep = [i for i, t in enumerate(out) if t not in {",", ".", "!"}]
        return [out[i] for i in keep], "+".join(kinds) or "none", keep
    return out, "+".join(kinds) or "none", None


# ================================================================ sinh câu
PLACEHOLDER = re.compile(r"\{(\w+)\}")


def fill(template: str, r: random.Random) -> str:
    def rep(m):
        key = m.group(1)
        if key in FILLERS:
            return r.choice(FILLERS[key])
        if key in SLOT_FUNCS:
            return f"[{SLOT_OF.get(key, key)}: {SLOT_FUNCS[key](r)}]"
        raise KeyError(key)
    s = PLACEHOLDER.sub(rep, template)
    return re.sub(r"\s+", " ", s).strip(" ,")


def make_sample(intent: str, tid: str, template: str, r: random.Random) -> dict:
    line = fill(template, r)
    tokens, tags = parse_markup(line)
    new_tokens, kind, keep = augment(tokens, r)
    if keep is not None:
        tags = [tags[i] for i in keep]
        # Bỏ dấu câu có thể làm cụm mất B- ở đầu: sửa lại cho đúng BIO.
        for i, t in enumerate(tags):
            if t.startswith("I-") and (i == 0 or tags[i - 1][2:] != t[2:]):
                tags[i] = "B-" + t[2:]
    return {"text": " ".join(new_tokens), "tokens": new_tokens, "tags": tags, "intent": intent,
            "template_id": tid, "aug": kind}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="data")
    ap.add_argument("--per-template", type=int, default=40, help="số câu sinh cho mỗi mẫu find_court")
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--val-ratio", type=float, default=0.1)
    args = ap.parse_args()
    r = random.Random(args.seed)
    os.makedirs(args.out, exist_ok=True)

    # Cân bằng intent: mỗi intent khoảng cùng tổng số câu, find_court nhiều gấp đôi vì là luồng chính.
    target_per_intent = {i: args.per_template * 20 for i in INTENTS}
    target_per_intent["find_court"] = args.per_template * 45

    train, val, test = [], [], []
    for intent in INTENTS:
        temps = [(f"{intent}#{k}", t) for k, t in enumerate(TEMPLATES[intent])]
        r.shuffle(temps)
        n_hold = max(1, round(len(temps) * HOLDOUT_RATIO))
        hold, seen = temps[:n_hold], temps[n_hold:]
        per_seen = max(3, target_per_intent[intent] // len(seen))
        seen_texts = set()
        for tid, t in seen:
            for _ in range(per_seen):
                s = make_sample(intent, tid, t, r)
                key = s["text"].lower()
                if key in seen_texts:   # bỏ câu trùng (mẫu ngắn như "hi" sinh lặp)
                    continue
                seen_texts.add(key)
                (val if r.random() < args.val_ratio else train).append(s)
        per_hold = max(3, per_seen // 2)
        hold_texts = set()
        for tid, t in hold:
            for _ in range(per_hold):
                s = make_sample(intent, tid, t, r)
                key = s["text"].lower()
                if key in hold_texts or key in seen_texts:
                    continue
                hold_texts.add(key)
                test.append(s)

    for name, rows in (("train", train), ("val", val), ("test_template", test)):
        r.shuffle(rows)
        with open(os.path.join(args.out, f"{name}.jsonl"), "w", encoding="utf-8") as f:
            for row in rows:
                f.write(json.dumps(row, ensure_ascii=False) + "\n")

    stats = {name: {"total": len(rows), "intents": Counter(x["intent"] for x in rows),
                    "slots": Counter(t[2:] for x in rows for t in x["tags"] if t.startswith("B-"))}
             for name, rows in (("train", train), ("val", val), ("test_template", test))}
    with open(os.path.join(args.out, "stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, ensure_ascii=False, indent=2)
    for name, st in stats.items():
        print(f"{name:14s} {st['total']:6d} câu | intents: {dict(st['intents'])}")


if __name__ == "__main__":
    main()
