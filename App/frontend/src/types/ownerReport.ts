import { CourtEnvironment, Sport } from './player';
import { VenueStatus } from './owner';

export interface OwnerVenueOption {
  id: string;
  name: string;
  status: VenueStatus;
}

/** pending = đang giữ chỗ (còn hạn), confirmed = đã thanh toán, completed = đã chơi. */
export type OwnerBookingStatus = 'pending' | 'confirmed' | 'completed';

export interface OwnerScheduleBooking {
  id: string;
  startHour: number;
  hours: number;
  startAt: string;
  endAt: string;
  status: OwnerBookingStatus;
  price: number;
  paymentStatus: string | null;
  playerName: string;
  playerPhone: string | null;
  holdExpiresAt: string | null;
}

export interface OwnerScheduleCourt {
  id: string;
  name: string;
  sport: Sport;
  environment: CourtEnvironment;
  isActive: boolean;
  bookings: OwnerScheduleBooking[];
}

export interface OwnerSchedule {
  venues: OwnerVenueOption[];
  venueId: string | null;
  date: string;
  hours: number[];
  courts: OwnerScheduleCourt[];
  summary: { bookings: number; bookedHours: number; openHours: number; confirmedAmount: number; pendingHolds: number };
  serverNow: string;
}

export interface OwnerUpcomingBooking {
  id: string;
  venueId: string;
  venueName: string;
  courtName: string;
  sport: Sport;
  startAt: string;
  endAt: string;
  status: OwnerBookingStatus;
  price: number;
  paymentStatus: string | null;
  playerName: string;
  playerPhone: string | null;
}

export interface OwnerRevenueDay {
  date: string;
  gross: number;
  net: number;
  bookings: number;
}

/** status: paid | refund_pending | refunded; payoutStatus: none | pending | paid. */
export interface OwnerRevenueTransaction {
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
  status: 'paid' | 'refund_pending' | 'refunded';
  payoutStatus: 'none' | 'pending' | 'paid';
  paidAt: string;
}

export interface OwnerRevenue {
  venues: OwnerVenueOption[];
  venueId: string | null;
  from: string;
  to: string;
  totals: {
    gross: number; commission: number; net: number; bookings: number;
    payoutPending: number; payoutPaid: number; refunds: number; refundCount: number;
  };
  days: OwnerRevenueDay[];
  byVenue: { venueId: string; venueName: string; gross: number; net: number; bookings: number }[];
  transactions: OwnerRevenueTransaction[];
  transactionsTruncated: boolean;
  serverNow: string;
}
