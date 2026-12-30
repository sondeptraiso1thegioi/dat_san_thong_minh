# Sun Sport — Zalo Mini App (người chơi)

> **Không còn dùng (30/12/2026).** Đây là cách làm Mini App cũ (viết riêng bằng ZaUI). Bản đang dùng là `../zalo-expo`, đóng gói chính app Expo thành Mini App; xem mục 7 của `../README.md`. Thư mục này được giữ lại để tham khảo.

Mini App chạy trong Zalo, dùng chung backend `App/backend` với ứng dụng Expo. Chỉ có chức năng của **người chơi**; chủ sân và admin dùng ứng dụng Sun Sport.

Công nghệ: React 18 + TypeScript, Vite, ZaUI (`zmp-ui`), `zmp-sdk`, Zustand, Axios. Cấu trúc theo template chính thức của Zalo (`zaui-coffee`).

## Đã có (bước 1, phần A — 01/12/2026)

- Đăng nhập bằng tài khoản người chơi (cùng API `/api/auth/login` với app). Tài khoản chủ sân/admin bị từ chối với thông báo.
- Trang chủ: trận sắp tới (`GET /api/player/home`); nếu Mini App được mở bằng link có `?ctx=<mã>` thì hiện thẻ "mở từ khung chat" (đọc ngữ cảnh làm ở bước sau).
- Lịch đặt: Tất cả / Sắp tới / Lịch sử, tải thêm (`GET /api/player/bookings`).
- Tài khoản: thông tin và đăng xuất.

Code dùng lại nguyên từ `frontend/src`: `types/`, `services/`, `api/axiosClient.ts`, `store/useAuthStore.ts`, `utils/format.ts`, `constants/sports.ts`. Viết lại cho trình duyệt: `api/config.ts` (đọc `.env` của Vite), `utils/storage.ts` (localStorage).

## Chạy trên máy tính

Cần backend chạy ở cổng 5100 như README chính. Backend đã cho phép origin `http://localhost:3000` qua `Cors:MiniAppOrigins` trong `backend/appsettings.json`.

```powershell
Set-Location .\zalo-miniapp
npm install
npm start
```

Mở **http://localhost:3000**. Thử mở từ "khung chat": **http://localhost:3000/?ctx=thu123456**.

Ngoài Zalo, trình duyệt có thể báo lỗi `api: "login"` trong Console: đó là `zmp-sdk` thử đăng nhập Zalo, bình thường khi chạy ngoài Zalo. Biểu tượng ở thanh dưới tải font từ máy chủ của Zalo nên cần Internet.

## Cấu hình

Sao chép `.env.example` thành `.env` khi cần đổi địa chỉ (file `.env` bị ignore):

- `VITE_API_URL`: để trống = `http://localhost:5100/api`.
- `VITE_PAYMENT_GATEWAY_URL`: để trống = `http://localhost:5110/api/MockGateway`.

Khi chạy trong Zalo trên điện thoại, hai địa chỉ này phải là HTTPS công khai (làm ở bước chạy trên điện thoại).

## Kiểm tra

```powershell
npm run typecheck
npm run build
```
