// Mini App chạy trên trình duyệt (máy tính) hoặc trong Zalo, không có expo-constants/Platform như app Expo.
// Địa chỉ đọc từ .env của Vite; để trống thì dùng backend trên cùng máy.
function trimSlash(value: string): string {
  return value.replace(/\/+$/, "");
}

const apiFromEnv = import.meta.env.VITE_API_URL?.trim();
const gatewayFromEnv = import.meta.env.VITE_PAYMENT_GATEWAY_URL?.trim();

export const apiBaseUrl = apiFromEnv ? trimSlash(apiFromEnv) : "http://localhost:5100/api";

/** Cổng thanh toán giả lập (App/payment-gateway), dùng cho nút "Giả lập khách đã quét QR". */
export const paymentGatewayUrl = gatewayFromEnv ? trimSlash(gatewayFromEnv) : "http://localhost:5110/api/MockGateway";
