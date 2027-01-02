# Sun Sport — Hệ thống đặt sân thể thao thông minh

Đồ án môn học: ứng dụng đặt sân **tennis, pickleball, cầu lông và bóng bàn** cho ba vai trò **người chơi**, **chủ sân** và **quản trị viên**. Ứng dụng chạy trên web, điện thoại và Zalo Mini App.

## Tính năng chính

**Nghiệp vụ đặt sân**
- Tìm sân, xem lịch trống, giữ chỗ chống trùng giờ, thanh toán QR, hủy đơn và hoàn tiền
- Chủ sân quản lý cụm sân, bảng giá theo khung giờ, lịch đặt, doanh thu, gói VIP
- Admin duyệt sân, quản lý tài chính, thống kê và cấu hình hệ thống

**Phần thông minh**
- **Gợi ý sân** theo khoảng cách, giờ chơi, thời tiết, thói quen và giá, với trọng số chỉnh được
- **Mô hình PhoBERT kết hợp CRF** tự huấn luyện để hiểu tin nhắn tiếng Việt: nhận diện ý định và trích xuất môn, ngày, giờ, khu vực
- **Chat Zalo OA mở Mini App theo ngữ cảnh**: khách nhắn với OA, OA hiểu yêu cầu và gửi link mở Mini App đã điền sẵn
- **Cảnh báo thời tiết** cho đơn sân ngoài trời và **đổi sân một chạm** sang sân có mái che hoặc trong nhà

## Công nghệ

| Phần | Công nghệ |
|---|---|
| Ứng dụng web và điện thoại | Expo, React Native, TypeScript |
| Backend | ASP.NET Core Web API, EF Core, SQL Server, JWT |
| Cổng thanh toán | ASP.NET Core, mô phỏng cổng QR |
| Zalo Mini App | Bản web build từ app Expo, đóng gói bằng `zmp-cli` |
| Hiểu tin nhắn | PhoBERT `vinai/phobert-base-v2` + CRF, PyTorch, FastAPI |
| Thời tiết và bản đồ | Open-Meteo, OpenStreetMap |

## Cấu trúc thư mục

```text
App/
  backend/          API ASP.NET Core, module gợi ý sân, chat Zalo OA
  backend.Tests/    Kiểm thử xUnit: 22 file, 235 ca kiểm thử
  frontend/         Ứng dụng Expo cho người chơi, chủ sân, admin
  payment-gateway/  Cổng thanh toán giả lập
  zalo-expo/        Đóng gói frontend thành Zalo Mini App
  ml/nlu/           Dữ liệu, notebook Colab, mô hình PhoBERT, serve.py
  database/         Schema SQL Server
  scripts/          Script cấu hình local và kiểm tra API
```

## Chạy nhanh

Cần Node.js, .NET SDK 8, SQL Server Express có database `DatSanThongMinh`, Python 3.10 đến 3.12. Mỗi lệnh chạy ở một cửa sổ PowerShell riêng, đứng trong thư mục `App`:

```powershell
# 1. Mô hình PhoBERT, cổng 5200
cd ml\nlu; .venv\Scripts\python -m uvicorn serve:app --port 5200

# 2. Backend, cổng 5100
dotnet run --project .\backend\DatSan.Api.csproj --framework net8.0

# 3. Cổng thanh toán giả lập, cổng 5110
dotnet run --project .\payment-gateway\PaymentGateway.csproj

# 4. Ứng dụng web, cổng 8081
cd frontend; npm run web
```

Mở `http://localhost:8081`. Tài khoản demo, mật khẩu `123456`: người chơi `an@datsan.vn`, chủ sân `owner1@datsan.vn`, admin `admin@datsan.vn`.

Hướng dẫn cài đặt lần đầu, cấu hình, đưa lên Zalo và xử lý lỗi xem ở [App/README.md](App/README.md).

## Kết quả mô hình hiểu tin nhắn

Đánh giá trên 147 câu chat viết tay:

| Mô hình | Độ chính xác ý định | Slot F1 | Đúng cả câu |
|---|---|---|---|
| TF-IDF + SVM / CRF, đối chứng | 0,898 | 0,934 | 0,789 |
| **PhoBERT + CRF, bản triển khai** | **0,959** | **0,934** | **0,837** |

Kiểm định McNemar cho p = 0,035 < 0,05, tức là PhoBERT hiểu ý định tốt hơn mô hình đối chứng có ý nghĩa thống kê. Chi tiết dữ liệu, thí nghiệm và cách huấn luyện lại xem ở [App/ml/nlu/README.md](App/ml/nlu/README.md).

## Tài liệu chi tiết

- [App/README.md](App/README.md): chức năng theo vai trò, cài đặt, cấu hình, danh sách API, kịch bản demo
- [App/ml/nlu/README.md](App/ml/nlu/README.md): mô hình PhoBERT kết hợp CRF
- [App/zalo-expo/README.md](App/zalo-expo/README.md): đóng gói Zalo Mini App

## Giới hạn

Zalo OA, cổng thanh toán và Mini App là bản giả lập hoặc bản Development, không chuyển tiền thật.
