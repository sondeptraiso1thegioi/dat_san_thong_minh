/** Hóa đơn đang chờ thanh toán (POST /player/bookings/{id}/payment). expiresAt = hạn giữ chỗ. */
export interface CheckoutResult {
  paymentId: string;
  bookingId: string;
  orderId: string;
  billId: string;
  amount: number;
  qrUrl: string;
  status: string;
  expiresAt: string | null;
  serverNow: string;
}
