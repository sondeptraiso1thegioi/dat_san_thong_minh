export interface VipPlan {
  id: string;
  name: string;
  durationDays: number;
  price: number;
  isActive: boolean;
}

export interface VipPlanInput {
  name: string;
  durationDays: number;
  price: number;
  isActive: boolean;
}

/** pending: chờ thanh toán; active có startAt ở tương lai = đã mua nối tiếp, chưa tới lượt. */
export type VipSubscriptionStatus = 'pending' | 'active' | 'expired' | 'cancelled';

export interface OwnerVipPurchase {
  subscriptionId: string;
  planName: string;
  durationDays: number;
  amount: number | null;
  status: VipSubscriptionStatus;
  paymentStatus: string | null;
  startAt: string | null;
  endAt: string | null;
  createdAt: string;
}

/** GET /owner/venues/{id}/vip. activeUntil: gói đang chạy hết hạn lúc nào; paidUntil: hạn xa nhất đã trả tiền. */
export interface OwnerVipOverview {
  venueId: string;
  venueName: string;
  venueStatus: string;
  canBuy: boolean;
  activeUntil: string | null;
  paidUntil: string | null;
  plans: VipPlan[];
  purchases: OwnerVipPurchase[];
  serverNow: string;
}

export interface VipCheckout {
  paymentId: string;
  subscriptionId: string;
  orderId: string;
  billId: string;
  amount: number;
  qrUrl: string;
  planName: string;
  durationDays: number;
  venueName: string;
  serverNow: string;
}

export interface VipPaymentStatus {
  paymentId: string;
  status: 'pending' | 'paid' | 'failed';
  subscriptionStatus: VipSubscriptionStatus;
  startAt: string | null;
  endAt: string | null;
}
