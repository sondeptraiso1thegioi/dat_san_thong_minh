import { Sport } from './player';

export interface AdminRefund {
  paymentId: string;
  bookingId: string;
  amount: number;
  status: 'refund_pending' | 'refunded';
  playerName: string;
  playerPhone: string | null;
  playerEmail: string;
  venueName: string;
  ownerName: string;
  courtName: string;
  sport: Sport;
  startAt: string;
  endAt: string;
  cancelReason: string | null;
  paidAt: string;
  orderId: string;
  transactionNo: string | null;
}

export interface AdminRefundList {
  pendingCount: number;
  pendingAmount: number;
  items: AdminRefund[];
}

/** eligible = đã chơi xong, được chuyển tiền cho chủ sân. */
export interface AdminPayoutItem {
  paymentId: string;
  bookingId: string;
  venueName: string;
  courtName: string;
  sport: Sport;
  playerName: string;
  startAt: string;
  endAt: string;
  amount: number;
  commission: number;
  ownerAmount: number;
  paidAt: string;
  eligible: boolean;
}

export interface AdminPayoutOwner {
  ownerId: string;
  ownerName: string;
  ownerEmail: string;
  ownerPhone: string | null;
  eligibleAmount: number;
  eligibleCount: number;
  upcomingAmount: number;
  upcomingCount: number;
  items: AdminPayoutItem[];
}

export interface AdminPayoutList {
  eligibleAmount: number;
  eligibleCount: number;
  owners: AdminPayoutOwner[];
  serverNow: string;
}

export interface AdminPayoutResult {
  ownerId: string;
  count: number;
  amount: number;
}
