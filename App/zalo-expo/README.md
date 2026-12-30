# Sun Sport — Zalo Mini App (đóng gói từ app Expo)

Mini App dùng **chính bản web của app Expo** (`App/frontend`), không viết giao diện riêng. Thư mục này chỉ chứa phần đóng gói.

## Cách hoạt động

Zalo không dùng `index.html` của dự án. Zalo tự cấp trang khung rồi nạp các file khai báo trong `app-config.json` (`listCSS`, `listSyncJS`). Công cụ `zmp` gọi kiểu này là dự án tuỳ chỉnh (`zmp deploy --existing`). `npm run build` làm 4 việc:

1. Chạy `expo export --platform web` trong `App/frontend` với `EXPO_PUBLIC_MINIAPP=1` và địa chỉ API trong `.env`.
2. Thêm `sun-boot.js` chạy trước bundle: tạo thẻ `#root` mà Expo cần, thêm CSS nền, ghi lại thư mục gốc của Mini App.
3. Sửa các đường dẫn `"/assets/..."` trong bundle thành đường dẫn theo thư mục gốc đó, vì trên Zalo app không nằm ở gốc tên miền.
4. Ghi `app-config.json` (sinh ra mỗi lần build, bị ignore; cấu hình gốc ở `app-config.base.json`).

Ở bản Mini App (`EXPO_PUBLIC_MINIAPP=1`), app Expo:
- chỉ cho tài khoản **người chơi**; chủ sân/admin thấy thông báo và nút Đăng xuất;
- giữ phiên bằng localStorage thay vì sessionStorage;
- như bản web, nếu mở bằng link có `?ctx=<mã>` thì hiện dải "Mở từ khung chat" (bước sau sẽ mở thẳng màn phù hợp).

Mã cho hai điểm trên nằm trong `frontend/src/utils/miniApp.ts`, `frontend/src/utils/storage.ts`, `frontend/src/navigation/RootNavigator.tsx`.

## Chạy thử trên máy (chưa cần Zalo)

Cần backend (5100) và cổng thanh toán giả lập (5110) đang chạy, và `App/frontend` đã `npm install`.

```powershell
Set-Location .\zalo-expo
npm run build
npm run preview
```

Mở **http://localhost:3000/?ctx=thu123456**. `preview` giả lập cách Zalo nạp app: app nằm dưới `/zapps/sun-sport/`, trang khung chỉ có `<div id="app">`, các file nạp theo `app-config.json`. Chạy được ở đây thì phần đóng gói đã đúng; còn lại là kiểm tra trong Zalo thật.

## Đưa lên Zalo (người dùng tự làm, có hướng dẫn riêng)

1. Tạo Mini App trên trang quản lý Mini App của Zalo, lấy App ID; cài `npm install -g zmp-cli`, chạy `zmp login`.
2. Mở đường hầm HTTPS cho backend (5100) và cổng thanh toán (5110); ghi hai địa chỉ vào `.env` (xem `.env.example`).
3. `npm run build` rồi `npm run deploy` (bản phát triển) hoặc `npm run deploy:testing`; quét mã QR bằng Zalo.

Giới hạn của `zmp deploy`: mỗi file tối đa 3 MB, cả gói tối đa 10 MB. Bundle hiện khoảng 1,9 MB.
