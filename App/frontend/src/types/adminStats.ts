import { Sport } from './player';

export interface AdminStats {
  from: string;
  to: string;
  totals: {
    bookings: number; bookedHours: number; gross: number; commission: number; payments: number;
    cancelledAfterPayment: number; newPlayers: number; newOwners: number;
    /** Tiền bán gói VIP (thuộc trọn nền tảng), không cộng vào gross/commission. */
    vipRevenue: number; vipPurchases: number;
  };
  days: { date: string; bookings: number; bookedHours: number; gross: number; commission: number }[];
  hours: { hour: number; bookedHours: number }[];
  venues: { venueId: string; venueName: string; ownerName: string; bookings: number; bookedHours: number; amount: number }[];
  sports: { sport: Sport; bookings: number; bookedHours: number }[];
  serverNow: string;
}
