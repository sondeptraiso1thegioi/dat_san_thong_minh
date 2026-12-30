import { BookingStatus } from "../types/booking";

export const bookingStatusView: Record<BookingStatus, { label: string; color: string; background: string }> = {
  pending: { label: "Đang giữ chỗ", color: "#966515", background: "#FFF4D6" },
  expired: { label: "Đã hết hạn giữ chỗ", color: "#778076", background: "#F0F1EA" },
  confirmed: { label: "Đã xác nhận", color: "#28563D", background: "#EAF0E8" },
  cancelled: { label: "Đã hủy", color: "#A93932", background: "#FFF1ED" },
  completed: { label: "Đã hoàn thành", color: "#3572A5", background: "#EAF3FC" },
};

export const paymentLabels: Record<string, string> = {
  pending: "Chờ thanh toán",
  paid: "Đã thanh toán",
  failed: "Thanh toán thất bại",
  refund_pending: "Chờ hoàn tiền",
  refunded: "Đã hoàn tiền",
};
