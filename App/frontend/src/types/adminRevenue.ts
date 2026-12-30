/** Doanh thu nền tảng (GET /admin/revenue): hoa hồng đặt sân + bán gói VIP, theo ngày thanh toán giờ Việt Nam. */
export interface AdminRevenue {
  from: string;
  to: string;
  totals: {
    total: number; bookingCommission: number; bookingGross: number; bookingPayments: number;
    vipRevenue: number; vipPurchases: number; refundCount: number; refundedCommission: number;
  };
  days: { date: string; commission: number; vip: number; total: number }[];
  venues: { venueId: string; venueName: string; ownerName: string; bookings: number; commission: number; vip: number; total: number }[];
  plans: { planName: string; purchases: number; amount: number }[];
  transactions: AdminRevenueTransaction[];
  transactionsTruncated: boolean;
  serverNow: string;
}

/** platformAmount: phần nền tảng giữ (hoa hồng, hoặc toàn bộ tiền VIP; 0 nếu đã hoàn tiền). */
export interface AdminRevenueTransaction {
  paymentId: string;
  type: 'booking' | 'vip';
  status: 'paid' | 'refund_pending' | 'refunded';
  venueName: string;
  ownerName: string;
  detail: string;
  amount: number;
  platformAmount: number;
  paidAt: string;
}
