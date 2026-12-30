# Mô hình hiểu tin nhắn OA (PhoBERT + CRF)

Thư mục này chứa toàn bộ phần học máy của Sun Sport: sinh dữ liệu, huấn luyện trên Google Colab, đánh giá và dịch vụ chạy mô hình cho backend.

**Bài toán.** Đọc một tin nhắn chat tiếng Việt, ví dụ *"tối mai 7h q7 đánh cầu lông 4 ng"*, rồi trả về:

- **Ý định** (9 loại): `find_court` (tìm/đặt sân), `ask_price`, `my_bookings`, `cancel_booking`, `find_players` (ghép kèo), `ask_weather` (hỏi thời tiết / nên chọn sân nào), `greeting`, `reset`, `out_of_scope`.
- **Thông tin trong câu** (7 loại, nhãn BIO theo âm tiết): `sport`, `date`, `time`, `radius`, `duration`, `people`, `other_sport` (môn Sun Sport không có: bóng đá, bóng chuyền…).

Sau đó các cụm được **chuẩn hóa** thành giá trị backend dùng được, ví dụ "tối mai 7h" thành ngày mai lúc 19:00, "trong 3km" thành 3,0 km, "cầu lông" thành `badminton`. Kết quả trả ra cùng dạng với bộ đọc từ khóa và Gemini sẵn có (`ParsedQuery`), nên backend chỉ cần thay bộ đọc.

---

## 1. Các file

| File | Nội dung |
|---|---|
| `nlu_common.py` | Danh sách nhãn, tách token, đọc nhãn dạng `[loại: cụm từ]`, giải mã BIO, **chuẩn hóa** ngày/giờ/km/số người/thời lượng/môn. Không cần torch |
| `gen_data.py` | Sinh dữ liệu từ mẫu câu + từ điển giá trị + biến đổi kiểu gõ chat; giữ riêng ~15% mẫu câu cho tập test |
| `real_test.txt` | **147 câu viết tay** để chấm điểm, không sinh từ mẫu. Định dạng `intent<TAB>câu có [nhãn: cụm]` |
| `baselines.py` | Mô hình đối chứng: TF-IDF (n-gram ký tự + từ) + LinearSVC cho ý định, CRF đặc trưng viết tay cho thông tin |
| `nlu_model.py` | Mô hình PhoBERT làm hai việc cùng lúc, vòng huấn luyện, đánh giá, lưu/nạp, lớp `Predictor` (mô hình lai nếu có `crf.pkl`) |
| `train_nlu.ipynb` | Notebook Colab: sinh dữ liệu → đối chứng → train → đánh giá → kiểm định → lưu mô hình → thí nghiệm thêm |
| `serve.py` | Dịch vụ FastAPI cho backend gọi: `GET /health`, `POST /parse` |
| `requirements-serve.txt` | Thư viện để chạy `serve.py` trên máy |
| `model/` | Mô hình đã train (khoảng 550 MB), **không đưa lên git** |

---

## 2. Dữ liệu

**Dữ liệu huấn luyện** do `gen_data.py` sinh ra, khoảng 6–7 nghìn câu. Số chính xác in ra ở ô sinh dữ liệu và trong `data/stats.json`.

- **Mẫu câu theo từng ý định**, ví dụ `"{pre}{me} {want} {book} {court} {sport} {date} lúc {hour}{suf}"`. Riêng `find_court` có thêm các câu ngắn trả lời tiếp như `"{sport}"`, `"{date} {time}"`.
- **Từ điển giá trị cho từng loại thông tin:**
  - nhiều cách viết môn: "cầu lông", "cầu", "badminton", "pick", "ten nít"…
  - ngày: "mai", "mốt", "t7", "cn", "thứ 7 tuần sau", "25/12"…
  - giờ: "7h", "19h30", "7 giờ tối", "chiều", "17h-19h", "giờ nào cũng được"…
  - bán kính, số người, thời lượng
  - môn không hỗ trợ
- **Biến đổi kiểu gõ chat**, giữ nguyên số token để nhãn vẫn khớp:
  - bỏ dấu (30%)
  - viết tắt "ko, dc, mk, ng, j, r…" (35%)
  - gõ sai: mất chữ, đảo chữ, lặp chữ (20%)
  - viết hoa lộn xộn, bỏ dấu câu
- **Chia tập**:
  - `train` và `val` từ ~85% mẫu câu
  - `test_template` từ ~15% mẫu câu **không xuất hiện khi train**, để đo khả năng hiểu cách nói mới

**Bộ test viết tay** `real_test.txt` (147 câu) là thước đo quan trọng nhất, vì không đi qua mẫu câu. Notebook tạo thêm `real_test_nodiac` bằng cách bỏ hết dấu bộ này, để đo độ bền với kiểu gõ không dấu.

Quy ước gán nhãn:
- Buổi trong ngày luôn là `time`, nên "tối mai" = `[time: tối] [date: mai]`.
- Môn không hỗ trợ là `other_sport`. Nếu khách muốn đặt sân thì ý định vẫn là `find_court`.

Thêm câu chat thật vào cuối `real_test.txt` để bộ test sát thực tế hơn.

---

## 3. Mô hình

- **Bộ mã hóa**: PhoBERT (`vinai/phobert-base-v2`).
  - Đầu **ý định** đọc vector đầu câu.
  - Đầu **thông tin** gán nhãn tại sub-token đầu tiên của mỗi từ.
  - Hàm mất mát = CE(ý định) + CE(thông tin).
- **Cấu hình mặc định** (`TrainConfig`):
  - 8 epoch, batch 32, learning rate 5e-5 cho bộ mã hóa và 1e-3 cho hai đầu ra
  - warmup 10%, fp16, `max_len` 64
  - dừng sớm sau 3 epoch không tiến bộ; giữ mô hình tốt nhất trên `val`
  - **không tách từ**, vì thí nghiệm cho thấy tách từ làm hỏng câu không dấu (mục 4)
- **Mô hình lai khi triển khai**: ý định lấy từ PhoBERT, thông tin lấy từ CRF. Thư mục mô hình có `crf.pkl` thì `Predictor` tự dùng CRF cho phần thông tin, và trả `slot_model: "crf"`.

Chỉ số đánh giá:
- **Ý định**: độ chính xác (accuracy) và macro-F1.
- **Thông tin**: F1 theo cụm (seqeval).
- **Đúng cả câu**: đúng ý định *và* đúng toàn bộ nhãn.

---

## 4. Kết quả

Mỗi cấu hình chạy 1 lần, seed 42, trên GPU T4 của Colab.

| Mô hình | Ý định: viết tay | Ý định: không dấu | Ý định: mẫu mới | Slot F1: viết tay | Slot F1: không dấu | Đúng cả câu: viết tay | Đúng cả câu: không dấu | Đúng cả câu: mẫu mới |
|---|---|---|---|---|---|---|---|---|
| TF-IDF+SVM / CRF (đối chứng) | 0,898 | 0,898 | 0,900 | 0,934 | 0,930 | 0,789 | 0,782 | 0,894 |
| XLM-RoBERTa | 0,912 | 0,871 | 0,861 | 0,937 | 0,921 | 0,816 | 0,748 | 0,833 |
| PhoBERT có tách từ | 0,959 | 0,905 | 0,882 | 0,926 | 0,905 | 0,823 | 0,728 | 0,844 |
| PhoBERT không tách từ | 0,959 | **0,946** | **0,924** | 0,914 | 0,922 | 0,789 | 0,796 | 0,882 |
| PhoBERT, 25% dữ liệu | 0,939 | 0,905 | 0,893 | 0,914 | 0,909 | 0,769 | 0,735 | 0,819 |
| **Lai: PhoBERT không tách từ + CRF** (bản triển khai) | **0,959** | **0,946** | **0,924** | 0,934 | 0,930 | **0,837** | **0,830** | **0,919** |

**Kiểm định McNemar** cho ý định trên câu viết tay, PhoBERT (có tách từ) so với SVM:
- PhoBERT sửa đúng **12 câu** SVM sai, chỉ làm sai **3 câu** SVM đúng.
- p = **0,035** < 0,05.

Bản không tách từ có cùng độ chính xác ý định trên câu viết tay. Ô train bản cuối trong notebook in lại kiểm định cho chính bản này.

**Nhận xét**
1. PhoBERT **hiểu ý định tốt hơn có ý nghĩa thống kê** (+6,1 điểm trên câu viết tay). Ý định quyết định cách OA trả lời: từ chối môn không có, tư vấn thời tiết, hay hủy sân.
2. **Bắt thông tin** dạng có cấu trúc (giờ, ngày, km) thì **CRF với đặc trưng viết tay vẫn ngang hoặc nhỉnh hơn**. Vì vậy chọn kiến trúc lai.
3. **Tách từ có hại với văn nói không dấu**: bỏ tách từ tăng 4,1 điểm ý định trên câu không dấu. Công cụ tách từ ghép sai khi câu không dấu, ví dụ "oi_minh".
4. PhoBERT **cần ít dữ liệu hơn**: chỉ 25% dữ liệu vẫn vượt mô hình truyền thống dùng toàn bộ dữ liệu.
5. PhoBERT tốt hơn XLM-RoBERTa (đa ngôn ngữ) về ý định. Đây là lý do chọn mô hình chuyên tiếng Việt.
6. Hai lần chạy cùng cấu hình (`phobert_no_segment` và `phobert_final`) cho số giống hệt nhau, tức là thí nghiệm **lặp lại được**.

**Hạn chế**
- Bộ test viết tay nhỏ (147 câu) và do nhóm tự viết.
- Mỗi cấu hình chỉ chạy 1 seed.
- Dữ liệu huấn luyện chủ yếu sinh từ mẫu câu.

Hướng tiếp theo: thu thêm tin nhắn thật, chạy nhiều seed để báo cáo dạng trung bình ± độ lệch chuẩn, rồi nén mô hình (ONNX/int8) để chạy thẳng trong .NET.

---

## 5. Huấn luyện lại trên Google Colab

1. **Tải thư mục lên Drive:** tải `ml/nlu` (không cần `model/`) lên Google Drive, đặt tên `sunsport-nlu` và để ngay trong *My Drive*.
2. **Đăng nhập Hugging Face:** PhoBERT-v2 là model **gated**.
   1. Vào trang `huggingface.co/vinai/phobert-base-v2` và bấm đồng ý điều khoản.
   2. Tạo token loại *Read*.
   3. Trong Colab, lưu token vào **Secrets** (biểu tượng chìa khóa) với tên `HF_TOKEN` và bật *Notebook access*.

   Không dán token vào ô code.
3. **Bật GPU:** Runtime → Change runtime type → **T4 GPU**.
4. **Chạy notebook:** mở `train_nlu.ipynb` và chạy từng ô từ trên xuống. Ô 4 train bản cuối, lưu `outputs/phobert_final` kèm `crf.pkl` và in kiểm định McNemar. Mất khoảng 5–10 phút.
5. **Lấy kết quả:** tải `outputs/phobert_final.zip` và `outputs/results_table.csv`. Các ảnh `training_curves.png` và `confusion_real_test.png` dùng cho báo cáo.
6. **Thí nghiệm thêm (tùy chọn):** ô 8 chạy có tách từ, XLM-RoBERTa và 25% dữ liệu; kết quả được cộng vào cùng bảng.

Notebook hết thời gian chạy thì không cần xóa kết quả cũ: chạy lại sẽ ghi đè file cùng tên. Muốn giữ bản cũ thì đổi tên thư mục `outputs` trước.

---

## 6. Chạy mô hình trên máy và nối với backend

```powershell
cd App\ml\nlu
python -m venv .venv                                            # chỉ lần đầu
.venv\Scripts\python -m pip install -r requirements-serve.txt   # chỉ lần đầu
# Giải nén phobert_final.zip để có model\phobert_final\crf.pkl
.venv\Scripts\python -m uvicorn serve:app --port 5200
```

- `GET http://localhost:5200/health` → `{"status": "ready", ...}`.
- `POST http://localhost:5200/parse` với `{"text": "...", "now": "2026-12-30T10:00:00+07:00"}`. Bỏ trống `now` thì lấy giờ máy. Trả về:

```json
{
  "intent": "find_court", "confidence": 0.98, "slot_model": "crf",
  "slots": [{"type": "time", "text": "tối", "start": 0, "end": 1}, ...],
  "parsed": {"sport": "badminton", "other_sport": null, "date": "2026-12-31", "hour": 19, "time": "19:00",
             "any_time": false, "radius_km": null, "near": true, "people": null, "duration_min": null},
  "latency_ms": 35.2
}
```

- Thử nhanh bằng giao diện: `http://localhost:5200/docs`.
- Mô hình đặt chỗ khác thì đặt biến môi trường `NLU_MODEL_DIR`.

**Nối với backend:** điền `"Nlu": { "BaseUrl": "http://localhost:5200" }` trong `backend/appsettings.json` rồi khởi động lại backend.
- Backend gọi qua `ZaloChat/NluClient.cs` và **kiểm tra lại mọi trường**: môn phải thuộc 4 môn, ngày trong 30 ngày tới, giờ 0–23, bán kính 0,5–50 km.
- `serve.py` tắt, lỗi hoặc quá 3 giây: OA tự dùng Gemini hoặc bộ đọc từ khóa.
- Độ tin cậy ý định dưới `MinConfidence` (0,5): ý định được đoán bằng từ khóa, các cụm thông tin vẫn lấy từ mô hình.
- Trang `/dev-chat` ghi "đọc bằng PhoBERT" khi mô hình đang được dùng.
