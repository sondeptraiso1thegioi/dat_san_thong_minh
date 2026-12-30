# Sun Sport — hệ thống đặt sân thể thao thông minh

Sun Sport là hệ thống đặt sân **tennis, pickleball, cầu lông và bóng bàn** cho ba vai trò: **người chơi**, **chủ sân** và **quản trị viên (admin)**. Ngoài các nghiệp vụ đặt sân, thanh toán, duyệt sân, doanh thu, hệ thống có các phần "thông minh":

- **Gợi ý sân** theo khoảng cách, giờ chơi, thời tiết, thói quen và giá (công thức chấm điểm có trọng số chỉnh được).
- **Chat Zalo OA → Zalo Mini App theo ngữ cảnh**: khách nhắn với OA, OA hiểu yêu cầu và gửi link mở Mini App đúng nội dung đã chat.
- **Mô hình PhoBERT tự huấn luyện** để hiểu tin nhắn tiếng Việt (ý định + thông tin), kết hợp CRF; có thí nghiệm và kiểm định thống kê (xem `ml/nlu/README.md`).
- **Cảnh báo thời tiết cho đơn sân ngoài trời** và **đổi sân một chạm** sang sân có mái che / trong nhà.

> Tài liệu này mô tả trạng thái code ngày 30/12/2026. Quy ước làm việc với trợ lý AI nằm ở `AGENTS.md`.

---

## Mục lục

1. [Công nghệ và cấu trúc thư mục](#1-công-nghệ-và-cấu-trúc-thư-mục)
2. [Chức năng theo vai trò](#2-chức-năng-theo-vai-trò)
3. [Các phần thông minh](#3-các-phần-thông-minh)
4. [Cài đặt lần đầu](#4-cài-đặt-lần-đầu)
5. [Cấu hình](#5-cấu-hình)
6. [Chạy hằng ngày](#6-chạy-hằng-ngày)
7. [Đưa lên Zalo Mini App](#7-đưa-lên-zalo-mini-app)
8. [Kịch bản demo](#8-kịch-bản-demo)
9. [Kiểm thử](#9-kiểm-thử)
10. [Danh sách API](#10-danh-sách-api)
11. [Lỗi hay gặp](#11-lỗi-hay-gặp)
12. [Phạm vi và hạn chế](#12-phạm-vi-và-hạn-chế)

---

## 1. Công nghệ và cấu trúc thư mục

| Phần | Công nghệ |
|---|---|
| Ứng dụng (web + điện thoại) | Expo SDK 58, React Native 0.88, React 19, TypeScript, React Navigation, Zustand, Axios, Leaflet + OpenStreetMap |
| Backend | ASP.NET Core Web API (multi-target `net8.0` / `net10.0`), EF Core, SQL Server, JWT |
| Cổng thanh toán | Ứng dụng ASP.NET Core riêng mô phỏng cổng QR (cổng 5110), ký HMAC-SHA256 |
| Zalo Mini App | Bản web build từ chính app Expo, đóng gói bằng `zmp-cli` |
| Hiểu ngôn ngữ | PhoBERT (`vinai/phobert-base-v2`) + CRF, PyTorch/Transformers, phục vụ qua FastAPI (cổng 5200) |
| Thời tiết / bản đồ | Open-Meteo (không cần khóa), Nominatim/OpenStreetMap |
| LLM (tùy chọn) | Gemini, chỉ dùng khi có khóa; không có thì dùng bộ đọc từ khóa |

```text
App/
  backend/            API: Controllers, Services, Repositories, Data, Models, DTOs, Config
    Recommendation/   Module gợi ý sân (chấm điểm, thời tiết, hiểu câu)
    ZaloChat/         OA giả lập: hội thoại, ngữ cảnh, gọi PhoBERT, tư vấn thời tiết
    wwwroot/          Trang thử chat OA (/dev-chat)
  backend.Tests/      xUnit: 19 file, 235 hàm test
  frontend/           Ứng dụng Expo (người chơi, chủ sân, admin)
  payment-gateway/    Cổng thanh toán giả lập
  zalo-expo/          Đóng gói frontend thành Zalo Mini App (cách đang dùng)
  zalo-miniapp/       Bản Mini App viết riêng bằng ZaUI (cách cũ, không còn dùng)
  ml/nlu/             Dữ liệu, notebook Colab, mô hình PhoBERT, serve.py
  database/           Schema SQL Server tham chiếu (database-sqlserver.sql)
  scripts/            Tạo cấu hình local, kiểm tra API bằng PowerShell
```

**Cơ sở dữ liệu** `DatSanThongMinh` có 12 bảng: `users`, `venues`, `courts`, `price_rules`, `bookings`, `vip_plans`, `vip_subscriptions`, `payments`, `weather_cache`, `suggestion_logs`, `ai_settings`, `reports`. Backend **không tạo hay sửa bảng, không chạy migration**; mọi tính năng mới dùng bảng có sẵn. Dữ liệu tạm (ngữ cảnh chat, mã quên mật khẩu, dấu "đã gửi cảnh báo") lưu trong bộ nhớ backend.

Hai trigger quan trọng trong DB: `trg_bookings_no_overlap` (chặn hai đơn chồng giờ trên cùng sân con) và `trg_price_rules_no_overlap` (chặn khung giá chồng nhau).

---

## 2. Chức năng theo vai trò

### 2.1 Chung cho mọi vai trò

- **Đăng nhập** một màn chung cho cả ba vai trò; mật khẩu bcrypt, JWT 60 phút mang vai trò lấy từ DB. Mỗi tài khoản đúng một vai trò. Web lưu phiên trong `sessionStorage`, điện thoại dùng SecureStore. Không có refresh token.
- **Đăng ký** cho người chơi và chủ sân (không đăng ký admin): họ tên, SĐT 10 số, email, mật khẩu 6–72 ký tự. Email/SĐT trùng trả 409. Đăng ký xong tự đăng nhập.
- **Quên mật khẩu**: nhập email → nhận **mã 6 số qua email** (SMTP) → nhập mã và mật khẩu mới. Mã lưu dạng băm HMAC, hết hạn 10 phút, sai 5 lần thì hủy, 60 giây mới gửi lại. Email chưa đăng ký báo "Tài khoản không tồn tại trong hệ thống." ngay dưới ô email. Chạy Development mà chưa cấu hình SMTP thì mã in ra cửa sổ backend.
- **Tài khoản**: sửa họ tên, SĐT; người chơi ghim địa chỉ trên bản đồ (dùng tính khoảng cách khi không bật định vị). Email không đổi được. **Đổi mật khẩu** cần mật khẩu hiện tại.
- Đổi hoặc đặt lại mật khẩu thì **mọi phiên khác bị đăng xuất**: JWT mang claim `pwd` (HMAC của `password_hash`), mỗi request so lại với DB.
- Nút **"Ghim theo địa chỉ này"** tìm tọa độ qua Nominatim (tối đa 1 request/giây, cache 1 ngày, ghi nguồn © OpenStreetMap).

### 2.2 Người chơi (5 tab: Trang chủ · Tìm sân · Gợi ý AI · Lịch đặt · Tài khoản)

- **Trang chủ**:
  - **banner cảnh báo thời tiết** cho đơn sân ngoài trời sắp tới (mục 3.4)
  - ô "Bạn muốn chơi gì?" gửi câu sang tab Gợi ý AI
  - trận sắp tới, sân nổi bật (VIP còn hạn trong bán kính mặc định), sân gần bạn
- **Tìm sân**:
  - tìm theo tên/khu vực không dấu, môn, bán kính, sân có mái, tiện ích
  - lọc theo ngày + giờ + thời lượng (tối đa 3 giờ) để chỉ hiện cụm còn sân trống kèm giá
  - xem dạng danh sách hoặc bản đồ
- **Chi tiết cụm sân**:
  - lưới giờ từng sân con trong 30 ngày tới (trống / đã đặt / đã qua / chưa có giá)
  - bản đồ, nút chỉ đường; chạm ô để chọn 1–3 giờ liên tiếp
- **Giữ chỗ**:
  - tạo đơn `pending`, giữ trong `booking_hold_minutes` phút (mặc định 10), mỗi người giữ 1 chỗ cùng lúc
  - backend khóa sân con (`UPDLOCK`) trong transaction để không ai đặt trùng
- **Thanh toán QR** qua cổng giả lập:
  - app hiện mã QR, hỏi trạng thái mỗi 3 giây
  - có nút demo "Giả lập khách đã quét QR" / "Giả lập thanh toán thất bại"
  - thành công thì đơn `confirmed`, tách hoa hồng nền tảng (mặc định 8%) và tiền chủ sân
- **Lịch đặt**:
  - lọc Tất cả / Sắp tới / Lịch sử, phân trang
  - xem chi tiết đơn và trạng thái thanh toán
- **Hủy đơn**:
  - giữ chỗ chưa thanh toán thì hủy được ngay
  - đơn đã thanh toán chỉ hủy khi còn **≥ 24 giờ** trước giờ chơi, payment chuyển `refund_pending` để admin hoàn tiền
- **Đổi sân vì thời tiết** ở màn Chi tiết đặt sân (mục 3.4).
- **Gợi ý AI**: gõ câu tự nhiên hoặc điền form; mỗi kết quả có lý do, cảnh báo thời tiết, điểm từng thành phần và nút Giữ chỗ (mục 3.1).

### 2.3 Chủ sân (4 tab: Cụm sân · Lịch đặt · Doanh thu · Tài khoản)

- **Đăng ký / sửa cụm sân 4 bước**:
  1. thông tin, ghim vị trí, giờ mở cửa, tiện ích
  2. sân con: môn, tên, **trong nhà / có mái che / ngoài trời**
  3. **bảng giá dạng lưới kiểu chọn ghế rạp phim**: tối đa 5 mức giá mỗi môn, tô theo ngày × giờ, kéo chuột tô nhiều ô, chép sang môn khác
  4. xem lại và gửi

  Cụm sân mới ở trạng thái **chờ duyệt**. Sửa tên/địa chỉ/vị trí của sân đã duyệt thì quay về chờ duyệt. Sân con không xóa, chỉ ngừng hoạt động, để giữ lịch sử đơn.
- **Lịch đặt**:
  - lưới giờ × sân con theo ngày, màu theo trạng thái; bấm vào đơn để xem khách (có nút gọi)
  - số liệu lượt đặt, tỉ lệ lấp đầy; chế độ Sắp tới
- **Doanh thu**:
  - 7 ngày / 30 ngày / tháng này / tháng trước, tính theo ngày khách thanh toán
  - khách trả, hoa hồng, **thực nhận**, chờ chuyển / đã chuyển
  - biểu đồ theo ngày, bảng theo cụm sân, danh sách giao dịch
- **Gói VIP**:
  - nút "Nâng cấp VIP / Gia hạn" trên cụm sân đã duyệt → chọn gói → thanh toán QR
  - gói kích hoạt ngay hoặc nối tiếp sau ngày hết hạn
  - sân VIP lên mục "Sân nổi bật" nhưng **không đổi thứ tự gợi ý AI**
- Mọi truy vấn lọc theo chủ sân đang đăng nhập; cụm sân của người khác trả 404.

### 2.4 Admin (6 tab: Duyệt sân · Tài chính · Doanh thu · Thống kê · Cấu hình · Tài khoản)

- **Duyệt sân**:
  - lọc Chờ duyệt / Đã duyệt / Bị từ chối / Đã ẩn
  - xem bản đồ, sân con, bảng giá
  - các thao tác:
    - **Duyệt**: cần ≥ 1 sân con hoạt động và có bảng giá
    - **Từ chối**: kèm lý do
    - **Ẩn**: hủy các đơn chưa tới giờ, payment đã trả chuyển chờ hoàn
    - **Khôi phục**
- **Tài chính**: tiền chuyển ngoài app, app chỉ ghi nhận trạng thái.
  - **Hoàn tiền**: danh sách chờ hoàn, bấm "Đã hoàn tiền".
  - **Chuyển tiền chủ sân**: gom theo chủ sân; chỉ lượt đã chơi xong mới đủ điều kiện chuyển.
- **Doanh thu nền tảng**:
  - hoa hồng đặt sân + tiền bán gói VIP, theo ngày, cụm sân, gói VIP
  - danh sách 200 giao dịch mới nhất
- **Thống kê**:
  - lượt đặt và giờ sân đã bán (theo giờ chơi), khung cao điểm
  - hoa hồng, hủy sau thanh toán, người dùng mới, xếp hạng cụm sân, tỉ trọng môn
  - không có thống kê theo khu vực vì bảng `venues` không có cột quận/tỉnh
- **Cấu hình** (ghi vào `ai_settings`):
  - tỷ lệ hoa hồng, số phút giữ chỗ, bán kính mặc định
  - các tham số gợi ý: trọng số, ngưỡng thời tiết, khoảng giờ, số gợi ý trả về
  - **quản lý gói VIP**: thêm / sửa / ngừng bán
  - chỉ báo Gemini đã cấu hình hay chưa, **không bao giờ trả khóa**

### 2.5 Job chạy nền

| Job | Chu kỳ | Việc |
|---|---|---|
| `BookingMaintenanceService` | 1 phút | Giữ chỗ quá hạn → `cancelled`; đơn đã qua giờ → `completed`; gói VIP hết hạn → `expired`; lượt mua VIP chờ quá 24 giờ → `cancelled` |
| `WeatherAlertJob` | 30 phút (chạy lần đầu sau 1 phút) | Quét đơn sân ngoài trời trong 24 giờ tới, gặp thời tiết xấu thì gửi email cảnh báo (mục 3.4) |

---

## 3. Các phần thông minh

### 3.1 Gợi ý sân (`backend/Recommendation/`)

```
score = wG·G + wT·T + wW·W + wH·H − wP·P
```
G: gần, T: đúng giờ, W: thời tiết, H: thói quen, P: giá. Trọng số và ngưỡng thời tiết chỉnh ở tab Cấu hình của admin.

| File | Vai trò |
|---|---|
| `ScoringEngine.cs` | Hàm thuần chấm điểm và sắp xếp; bằng điểm thì giờ sớm trước; VIP không đổi thứ tự |
| `WeatherScoring.cs` | Mưa ≥ ngưỡng → nóng/UV → gió → trời đẹp; không có dự báo → 0,5 |
| `ReasonBuilder.cs` | Lý do từ 1–2 thành phần đóng góp nhiều nhất, cảnh báo cho sân ngoài trời |
| `WeatherForecastService.cs`, `OpenMeteoClient.cs` | Đọc `weather_cache`, cũ hơn 1 giờ thì gọi Open-Meteo (7 ngày tới) |
| `QueryParsing.cs` | Hiểu câu bằng Gemini (nếu có khóa) hoặc **bộ đọc từ khóa tiếng Việt** |
| `RecommendationService.cs` | Hiểu yêu cầu → vị trí → lọc sân trống → thời tiết → chấm điểm → ghi `suggestion_logs` |

Đặt sân từ một gợi ý thì đơn có `source = 'ai'` và lựa chọn được ghi vào `suggestion_logs`.

### 3.2 Chat Zalo OA → Mini App theo ngữ cảnh (`backend/ZaloChat/`)

```text
Khách nhắn OA ──webhook──▶ backend hiểu tin nhắn ──▶ gộp với các tin trước (30 phút)
      ▲                                                    │ đủ môn + thời gian
      │                                                    ▼
      └── tin trả lời + nút "Mở Sun Sport" ◀── tạo mã ngữ cảnh ctx (24 giờ)
                     │
                     ▼
   Zalo Mini App mở link ...&ctx=<mã> ──▶ GET /api/chat/context/{mã} ──▶ tab Gợi ý AI điền sẵn yêu cầu
```

- **OA giả lập**: tài khoản Zalo cá nhân không tạo được OA thật (cần giấy phép doanh nghiệp), nên webhook được giả lập.
  - API là `POST /api/chat-sim/webhook`, nhận đúng dạng sự kiện `user_send_text` của Zalo.
  - Câu trả lời kèm thân yêu cầu mà backend *sẽ* gửi lên API của Zalo nếu là OA thật.
  - Trang thử ở `http://localhost:5100/dev-chat`, chỉ chạy khi Development.
- **Thứ tự hiểu tin nhắn**: PhoBERT (nếu `serve.py` đang chạy) → Gemini (nếu có khóa) → bộ đọc từ khóa. Lỗi hoặc không chắc thì tự quay về bộ sau.
- **Định tuyến theo ý định**:

| Ý định | OA trả lời |
|---|---|
| Tìm sân | Hỏi tiếp môn / thời gian còn thiếu; đủ thì gửi link Mini App |
| Môn không có (bóng đá, bóng chuyền…) | "Hiện Sun Sport chưa có sân bóng đá, hệ thống mới có 4 môn…", vẫn giữ ngày giờ khách đã nói |
| Hỏi thời tiết / nên chọn sân nào | Dự báo + khuyên sân trong nhà / mái che / ngoài trời + tên sân phù hợp; đủ thông tin thì kèm link |
| Hỏi giá, xem lịch, hủy sân, ghép kèo | Câu hướng dẫn ngắn (chỉ khi dùng PhoBERT) |
| Ngoài phạm vi | Báo chỉ hỗ trợ đặt sân 4 môn |
| Làm lại | Xóa hội thoại |

### 3.3 Mô hình hiểu ngôn ngữ PhoBERT + CRF (`ml/nlu/`)

- **Mô hình**: PhoBERT làm hai việc cùng lúc:
  - đoán **9 ý định**: tìm sân, hỏi giá, xem lịch, hủy sân, ghép kèo, hỏi thời tiết, chào hỏi, làm lại, ngoài phạm vi
  - gán nhãn BIO cho **7 loại thông tin**: môn, ngày, giờ, bán kính, thời lượng, số người, môn không hỗ trợ
- **Triển khai**: dùng **mô hình lai**, ý định lấy từ PhoBERT (không tách từ), thông tin lấy từ CRF.
- **Dữ liệu**: khoảng 6.000 câu sinh từ mẫu, có biến đổi kiểu gõ chat (bỏ dấu, viết tắt, gõ sai), cộng 147 câu viết tay để chấm điểm.
- **Kết quả** trên câu viết tay, so với đối chứng TF-IDF+SVM/CRF:

| | Đối chứng | Mô hình lai |
|---|---|---|
| Ý định đúng | 0,898 | **0,959** (McNemar p = 0,035) |
| Đúng cả câu | 0,789 | **0,837** |
| Đúng cả câu, câu không dấu | 0,782 | **0,830** |

- **Cách chạy**: `serve.py` (FastAPI, cổng 5200). Backend gọi qua `ZaloChat/NluClient.cs` khi `Nlu:BaseUrl` có giá trị.

Chi tiết dữ liệu, cách train trên Colab và bảng thí nghiệm đầy đủ: **`ml/nlu/README.md`**.

### 3.4 Cảnh báo thời tiết và đổi sân một chạm

- **Phạm vi**: đơn đã thanh toán hoặc đang giữ chỗ, ở **sân ngoài trời**, chưa tới giờ chơi.
- **Điều kiện xấu**: mưa, nắng nóng/UV cao hoặc gió mạnh, theo ngưỡng `weather_rules` (giờ nặng nhất trong các giờ chơi).
- **Ba nơi báo**:
  1. **Banner vàng trên Trang chủ**: đơn trong 3 ngày tới, tối đa 3 đơn; bấm vào mở thẳng Chi tiết đặt sân, bấm ✕ để ẩn.
  2. **Thẻ cảnh báo ở Chi tiết đặt sân**: số liệu dự báo và nút **"Đổi sang …"** cho từng sân còn trống. Trời đẹp thì chỉ hiện một dòng nhỏ.
  3. **Email** do job gửi cho đơn trong 24 giờ tới, mỗi đơn một lần.
- **Đổi sân**:
  - Chỉ sang sân con **cùng cụm, cùng môn, cùng giờ, có mái che hoặc trong nhà, còn trống**.
  - **Giá giữ nguyên** vì bảng giá tính theo cụm sân + môn.
  - Backend khóa sân đích và kiểm tra trùng như lúc giữ chỗ; trigger chống trùng là lớp bảo vệ cuối.
  - Đơn đã thanh toán còn **dưới 24 giờ không hủy được**, nên đổi sân là lối thoát duy nhất khi trời mưa.
- **Giả lập để demo**: đặt `WeatherAlert:SimulateCondition` = `rain` / `hot` / `windy`. Chỉ có tác dụng khi chạy Development, giao diện ghi rõ "(Thời tiết đang giả lập để demo.)".

---

## 4. Cài đặt lần đầu

Cần:
- Node.js và npm
- .NET SDK 8 trở lên (restore cả `net10.0` thì cần SDK 10)
- SQL Server `.\SQLEXPRESS` có database `DatSanThongMinh` đã nhập dữ liệu (`database/database-sqlserver.sql`)
- Python 3.10–3.12 (cho `serve.py`)
- `cloudflared` và `zmp-cli` (`npm install -g zmp-cli`), nếu đưa lên Zalo

Tại thư mục `App`:

```powershell
# 1. Tạo cấu hình local (chuỗi kết nối Windows Authentication, khóa JWT, khóa cổng thanh toán, frontend/.env).
#    Chỉ chạy LẦN ĐẦU; chạy lại có thể ghi đè appsettings.Local.json đã có cấu hình email.
.\scripts\setup-local.ps1

# 2. Backend và frontend
dotnet restore .\backend\DatSan.Api.csproj
Set-Location .\frontend; npm install; Set-Location ..

# 3. Môi trường Python cho mô hình
Set-Location .\ml\nlu
python -m venv .venv
.venv\Scripts\python -m pip install -r requirements-serve.txt
Set-Location ..\..
```

Mô hình đã train (khoảng 550 MB, không đưa lên git): giải nén `phobert_final.zip` từ Google Drive vào `ml\nlu\model\`. Đúng thì phải có file `ml\nlu\model\phobert_final\crf.pkl`.

---

## 5. Cấu hình

Các file chứa bí mật **đều bị ignore**, không commit: `backend/appsettings.Local.json`, `payment-gateway/appsettings.Local.json`, `frontend/.env`, `zalo-expo/.env`.

### `backend/appsettings.json` (đưa lên git, không chứa bí mật)

| Mục | Ý nghĩa |
|---|---|
| `Nlu:BaseUrl` | `http://localhost:5200` để dùng PhoBERT; để trống thì OA dùng Gemini/từ khóa. Kèm `TimeoutSeconds` (3) và `MinConfidence` (0,5: thấp hơn thì đoán ý định bằng từ khóa) |
| `WeatherAlert` | `Enabled`, `IntervalMinutes` (30), `HoursAhead` (24, phạm vi gửi email), `SimulateCondition` (`""` khi chạy thật) |
| `Zalo:MiniAppLaunchUrl` | Link bản Mini App đang thử, dạng `https://zalo.me/s/<MINI_APP_ID>/?env=DEVELOPMENT&version=zdev-xxxx`; đổi sau mỗi lần deploy; sửa xong có hiệu lực ngay |
| `Zalo:ContextLifetimeHours`, `Zalo:ConversationMinutes` | Link ngữ cảnh dùng được 24 giờ; khách im lặng quá 30 phút thì hội thoại bắt đầu lại |
| `Weather`, `Geocoding` | Địa chỉ Open-Meteo, Nominatim (User-Agent riêng) |
| `Cors:MiniAppOrigins` | Origin của Mini App (`https://h5.zdn.vn`) và bản xem thử local |

### `backend/appsettings.Local.json` (tự tạo, không commit)

- `ConnectionStrings`, `Jwt:Key`, `PaymentGateway:SecretKey`: do `setup-local.ps1` tạo.
- `Email`: SMTP để gửi mã quên mật khẩu và email cảnh báo thời tiết (`Host`, `Port`, `UserName`, `Password`, `FromAddress`). Gmail cần **mật khẩu ứng dụng**, không dùng mật khẩu đăng nhập.
- `Llm` (tùy chọn): `{ "Provider": "gemini", "ApiKey": "...", "Model": "..." }`.

### `zalo-expo/.env` (không commit)

`APP_ID`, `ZMP_TOKEN` (do `zmp login` tạo, sống khoảng 24 giờ), `MINIAPP_API_URL` (địa chỉ HTTPS của backend, đầy đủ tới `/api`), `MINIAPP_PAYMENT_GATEWAY_URL` (đầy đủ tới `/api/MockGateway`). Mẫu ở `zalo-expo/.env.example`.

---

## 6. Chạy hằng ngày

Mỗi lệnh chạy ở **một cửa sổ PowerShell riêng**, đứng ở thư mục `App`. SQL Server `SQLEXPRESS` phải đang chạy (Services → SQL Server (SQLEXPRESS) → Start).

| # | Thành phần | Lệnh | Kiểm tra |
|---|---|---|---|
| 1 | Mô hình PhoBERT (5200) | `cd ml\nlu` rồi `.venv\Scripts\python -m uvicorn serve:app --port 5200` | `http://localhost:5200/health` → `"status":"ready"` |
| 2 | Backend (5100) | `dotnet run --project .\backend\DatSan.Api.csproj --framework net8.0` | `http://localhost:5100/api/health` → `ready`; trang chat `http://localhost:5100/dev-chat`; Swagger `/swagger` |
| 3 | Cổng thanh toán (5110) | `dotnet run --project .\payment-gateway\PaymentGateway.csproj` | |
| 4 | Ứng dụng web (8081) | `cd frontend` rồi `npm run web` | `http://localhost:8081` |

Mở `http://localhost:5100` mà thấy lỗi 401 "Phiên đăng nhập đã hết hạn…" là **bình thường**, vì mọi API đều cần đăng nhập trừ một số đường dẫn công khai.

**Tài khoản demo** (mật khẩu `123456`):

| Vai trò | Email |
|---|---|
| Người chơi | `an@datsan.vn` |
| Chủ sân | `owner1@datsan.vn` |
| Admin | `admin@datsan.vn` |

**Chạy trên điện thoại bằng Expo Go**:
- Dùng `npm run start` trong `frontend`; điện thoại và máy tính cùng mạng.
- API ở máy khác thì sửa `EXPO_PUBLIC_API_URL` trong `frontend/.env`.
- IP máy đổi thì chạy lại `setup-local.ps1` để cập nhật CORS (lưu ý: script có thể ghi đè `appsettings.Local.json`).

Tắt: **Ctrl+C** ở từng cửa sổ.

---

## 7. Đưa lên Zalo Mini App

Mini App là bản web tĩnh build từ `frontend` (biến `EXPO_PUBLIC_MINIAPP=1`). Vì vậy **sửa frontend thì phải build và deploy lại**. Bốn thành phần ở mục 6 phải đang chạy.

1. **Mở 2 đường hầm HTTPS**, mỗi lệnh một cửa sổ. Địa chỉ đổi sau mỗi lần chạy.
   ```powershell
   cloudflared tunnel --url http://localhost:5100
   cloudflared tunnel --url http://localhost:5110
   ```
2. **Ghi địa chỉ vào `zalo-expo\.env`**:
   ```dotenv
   MINIAPP_API_URL=https://<địa-chỉ-5100>.trycloudflare.com/api
   MINIAPP_PAYMENT_GATEWAY_URL=https://<địa-chỉ-5110>.trycloudflare.com/api/MockGateway
   ```
3. **Build và deploy** trong `zalo-expo`:
   ```powershell
   npm run build
   npm run deploy
   ```
   Báo lỗi token thì chạy `zmp login` rồi deploy lại. Muốn xem thử trên máy trước khi đưa lên Zalo: `npm run preview` → `http://localhost:3000/?ctx=thu123456`.
4. **Quét mã QR** terminal in ra bằng Zalo trên điện thoại.
   - Tài khoản Zalo đó phải là thành viên Developer của Zalo App.
   - Link ngắn `zalo.me/s/<ID>/` sẽ báo "ứng dụng đang phát triển" vì chưa có bản Live; phải dùng link có `env=DEVELOPMENT&version=zdev-...`.
5. **Dán link trong mã QR** vào `Zalo:MiniAppLaunchUrl` của `backend\appsettings.json`.

Giới hạn của `zmp deploy`: mỗi file tối đa 3 MB, cả gói tối đa 10 MB (bundle hiện khoảng 2 MB). Cảnh báo `favicon.ico ... will not be uploaded` không ảnh hưởng gì.

---

## 8. Kịch bản demo

**Chatbot** (`http://localhost:5100/dev-chat`, dưới mỗi câu trả lời phải có "đọc bằng PhoBERT"):

| Nhắn | Kết quả mong đợi |
|---|---|
| `tối mai 7 giờ đánh cầu lông` | Đủ thông tin → nút "Mở Sun Sport" + QR; quét bằng Zalo thì Mini App mở tab Gợi ý AI điền sẵn |
| `đặt sân bóng đá tối mai 7h` rồi `cầu lông` | Báo chỉ có 4 môn, giữ ngày giờ; nhắn môn xong thì gửi link |
| `mai có mưa không, nên đánh sân nào` | Dự báo + khuyên loại sân + tên sân phù hợp |
| `mai mưa quá, hủy sân giúp mình` | Ý định **hủy sân** (bộ đọc từ khóa sẽ hiểu nhầm thành hỏi thời tiết) |
| `làm lại` | Xóa hội thoại |

**Cảnh báo thời tiết và đổi sân:**
1. *(Lần đầu)* Chủ sân thêm vào cụm có sân Tennis ngoài trời một sân con Tennis **trong nhà** hoặc **có mái che**.
2. Người chơi đặt sân Tennis **ngoài trời cho ngày mai** và thanh toán.
3. Trời đang đẹp thì đặt `"SimulateCondition": "rain"` trong `appsettings.json` rồi lưu.
4. Mở Trang chủ: thấy **banner vàng**. Bấm vào để sang Chi tiết đặt sân, bấm **Đổi sang …**, rồi **Xác nhận đổi**.
5. Ở `/dev-chat`, bấm **Quét cảnh báo ngay** để gửi email. Tài khoản demo có email giả, nên muốn nhận thư thật thì dùng tài khoản đăng ký bằng email thật.
6. Demo xong trả `SimulateCondition` về `""`.

---

## 9. Kiểm thử

```powershell
dotnet test .\backend.Tests\DatSan.Api.Tests.csproj     # 19 file, 235 hàm test (không cần DB)
Set-Location .\frontend; npm run typecheck; npm run build:web
```

Script PowerShell kiểm tra API thật, cần backend đang chạy với dữ liệu demo. Các script chỉ đọc, không sửa dữ liệu:
- `scripts/verify-auth.ps1`: đăng nhập ba vai trò, sai mật khẩu, đăng ký bị từ chối, truy cập thiếu JWT.
- `scripts/verify-player.ps1`: tìm sân, giá khung giờ, trang chủ, vị trí, mã lỗi.
- `scripts/verify-owner.ps1`: cụm sân của chủ sân, quyền truy cập, dữ liệu sai.

Một số nhóm test đáng chú ý:
- `RecommendationScoringTests`: các ca chấm điểm bắt buộc trong tài liệu thiết kế.
- `PaymentServiceTests`: chữ ký, số tiền, callback lặp lại, tiền về muộn.
- `ZaloChatTests`: hội thoại OA, môn không hỗ trợ, tư vấn thời tiết, dự phòng khi PhoBERT lỗi.
- `WeatherAlertTests`: luật đổi sân, banner Trang chủ, email gửi một lần, giả lập chỉ ở Development.

---

## 10. Danh sách API

Tất cả trả về dạng `{ "data": ... }`. Lỗi trả `{ "message", "code" }` với mã HTTP tương ứng. Mặc định mọi API cần JWT, trừ các dòng ghi **công khai**.

| Nhóm | API |
|---|---|
| Xác thực (công khai) | `POST /api/auth/login`, `/register`, `/forgot-password`, `/reset-password` |
| Tài khoản | `GET/PATCH /api/me`, `POST /api/me/password`; `GET /api/geocode?q=` |
| Người chơi | `GET /api/player/home`, `GET /api/player/venues`, `GET /api/player/venues/{id}?date=` |
| Đặt sân | `POST /api/player/bookings`, `GET /api/player/bookings?view=&page=&pageSize=`, `GET /api/player/bookings/active-hold`, `GET /api/player/bookings/{id}`, `POST /api/player/bookings/{id}/cancel` |
| Thanh toán | `POST /api/player/bookings/{id}/payment`; `POST /api/payments/callback` (công khai: cổng thanh toán gọi, backend kiểm tra chữ ký; mã đơn `SS…` cho đặt sân, `VIP…` cho gói VIP) |
| Thời tiết | `GET /api/player/weather-alerts` (banner), `GET /api/player/bookings/{id}/weather`, `POST /api/player/bookings/{id}/switch-court` `{courtId}` |
| Gợi ý | `POST /api/recommendations` `{text}` hoặc `{sport, date, time, radiusKm, lat, lng}` |
| Chat / Mini App | `GET /api/chat/context/{token}` (Mini App đọc ngữ cảnh); `POST /api/chat-sim/webhook` (công khai, chỉ Development) |
| Chủ sân | `GET/POST /api/owner/venues`, `GET/PUT /api/owner/venues/{id}`, `GET /api/owner/bookings/schedule?venueId=&date=`, `GET /api/owner/bookings/upcoming`, `GET /api/owner/revenue?from=&to=&venueId=` |
| VIP | `GET/POST /api/owner/venues/{id}/vip`, `GET /api/owner/vip/payments/{paymentId}`; `GET/POST /api/admin/vip-plans`, `PUT /api/admin/vip-plans/{id}` |
| Admin | `GET /api/admin/venues?status=`, `GET /api/admin/venues/{id}`, `POST /api/admin/venues/{id}/approve\|reject\|hide\|restore`; `GET /api/admin/finance/refunds`, `POST /api/admin/finance/refunds/{paymentId}/complete`, `GET /api/admin/finance/payouts`, `POST /api/admin/finance/payouts/{ownerId}/pay`; `GET /api/admin/revenue?from=&to=`; `GET /api/admin/stats/traffic?from=&to=`; `GET/PUT /api/admin/settings` |
| Dev / sức khỏe | `GET /api/health` (công khai); `POST /api/dev/weather-alerts/scan` (công khai, chỉ Development) |

Dịch vụ PhoBERT (`serve.py`, cổng 5200): `GET /health`, `POST /parse` `{text, now}`.

---

## 11. Lỗi hay gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Backend không kết nối được DB | Bật dịch vụ SQL Server (SQLEXPRESS); kiểm tra chuỗi kết nối trong `appsettings.Local.json` |
| Cổng 5100 đang bị dùng | Backend cũ còn chạy: tìm cửa sổ cũ và bấm Ctrl+C |
| Chat vẫn "đọc bằng bộ đọc từ khóa" | `serve.py` chưa chạy, hoặc `Nlu:BaseUrl` trống |
| `/health` của 5200 báo `no_model` | Thiếu thư mục `ml\nlu\model\phobert_final` |
| `No module named ...` khi chạy uvicorn | Chưa `cd ml\nlu`, hoặc chưa cài `requirements-serve.txt` vào `.venv` |
| Quên mật khẩu không gửi được mail | Chưa cấu hình `Email` hoặc chưa khởi động lại backend sau khi sửa `appsettings.Local.json` |
| Không thấy thẻ / banner cảnh báo thời tiết | Đơn không ở sân ngoài trời, đã qua giờ, ngoài 3 ngày, hoặc trời đẹp và chưa bật giả lập |
| Cảnh báo báo "không còn sân trống" | Cụm sân chưa có sân có mái che / trong nhà cùng môn còn trống khung giờ đó |
| cloudflared báo 429 | Bị giới hạn số lần mở: đợi vài phút rồi chạy lại |
| Mini App không tải được dữ liệu | Địa chỉ đường hầm đã đổi mà chưa sửa `.env` rồi build và deploy lại, hoặc cloudflared đã tắt |
| Điện thoại báo "ứng dụng đang phát triển" | Đang mở link ngắn; dùng link `env=DEVELOPMENT&version=zdev-...` hoặc quét QR |
| Mini App chỉ mở được ở máy mình | Tài khoản Zalo kia chưa được thêm làm Developer của Zalo App |

---

## 12. Phạm vi và hạn chế

- **Zalo OA, cổng thanh toán và Mini App là giả lập / bản Development.** OA thật cần giấy phép doanh nghiệp. Thanh toán không chuyển tiền thật; ảnh QR chỉ để minh họa.
- **Không thêm bảng theo quy ước dự án.** Ngữ cảnh chat, mã quên mật khẩu và dấu "đã gửi cảnh báo" lưu trong bộ nhớ: khởi động lại backend thì mất. Link chat cũ báo hết hạn, một đơn có thể bị cảnh báo lại một lần.
- **Mô hình PhoBERT:**
  - bộ test viết tay mới có 147 câu và mỗi cấu hình chạy 1 seed
  - phần lớn dữ liệu huấn luyện sinh từ mẫu câu
  - phần bắt thông tin (slot) của CRF vẫn ngang hoặc nhỉnh hơn PhoBERT
- **Thời tiết** là dự báo trung bình tại các cụm sân, không theo vị trí người chơi trong chat. Đổi sân chỉ trong **cùng cụm sân**: đổi sang cụm khác cần xử lý chênh lệch giá.
- Không có thống kê theo khu vực, vì bảng `venues` không có cột quận/tỉnh. Chưa có ảnh cụm sân.
- Tính năng ghép kèo mới dừng ở việc chatbot nhận ra ý định, chưa có luồng nghiệp vụ.
