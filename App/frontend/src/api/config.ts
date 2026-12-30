import Constants from 'expo-constants';
import { Platform } from 'react-native';

/** Máy đang chạy backend/cổng thanh toán: hostname của web, hoặc máy chạy Expo khi mở trên điện thoại. */
function resolveHost(): string {
  let host = Platform.OS === 'web' ? window.location.hostname : '';
  if (!host && Constants.expoConfig?.hostUri) {
    host = new URL(`http://${Constants.expoConfig.hostUri}`).hostname;
  }
  if (!host || host === 'localhost' || host === '127.0.0.1') {
    host = Platform.OS === 'android' ? '10.0.2.2' : 'localhost';
  }
  return host;
}

function resolveApiUrl(): string {
  const configured = process.env.EXPO_PUBLIC_API_URL?.trim();
  if (configured) return configured.replace(/\/+$/, '');
  return `http://${resolveHost()}:${process.env.EXPO_PUBLIC_API_PORT || '5100'}/api`;
}

/** Cổng thanh toán giả lập (App/payment-gateway). App gọi thẳng cổng khi bấm "Giả lập khách đã quét QR", giống Cinema. */
function resolvePaymentGatewayUrl(): string {
  const configured = process.env.EXPO_PUBLIC_PAYMENT_GATEWAY_URL?.trim();
  if (configured) return configured.replace(/\/+$/, '');
  return `http://${resolveHost()}:${process.env.EXPO_PUBLIC_PAYMENT_GATEWAY_PORT || '5110'}/api/MockGateway`;
}

export const apiBaseUrl = resolveApiUrl();
export const paymentGatewayUrl = resolvePaymentGatewayUrl();
