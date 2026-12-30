import { NavigatorScreenParams } from '@react-navigation/native';
import { Sport } from '../types/player';
import { ChatLaunchContext } from '../types/chatContext';

export type PlayerTabRoutes = {
  Home: undefined;
  Search: { sport?: Sport } | undefined;
  /** text + nonce: câu gõ từ Trang chủ, tự chạy gợi ý khi mở tab. chat: yêu cầu khách nhắn với Zalo OA (Mini App mở từ link ?ctx=). */
  Suggest: { text?: string; chat?: ChatLaunchContext; nonce?: number } | undefined;
  Bookings: undefined;
  Account: undefined;
};

export type OwnerTabRoutes = {
  Venues: undefined;
  OwnerBookings: undefined;
  Revenue: undefined;
  OwnerAccount: undefined;
};

export type AdminTabRoutes = {
  AdminVenues: undefined;
  Finance: undefined;
  AdminRevenue: undefined;
  Stats: undefined;
  Settings: undefined;
  AdminAccount: undefined;
};

export type RootRoutes = {
  /** email: điền sẵn sau khi đặt lại mật khẩu. */
  Login: { email?: string } | undefined;
  Register: undefined;
  ForgotPassword: { email?: string } | undefined;
  Player: NavigatorScreenParams<PlayerTabRoutes> | undefined;
  /** sport/date/startHour/hours (tùy chọn): chọn sẵn khung giờ người chơi đã lọc ở Tìm sân. */
  VenueDetail: { venueId: string; name: string; sport?: Sport; date?: string; startHour?: number; hours?: number };
  BookingHold: { bookingId: string };
  Payment: { bookingId: string };
  Owner: NavigatorScreenParams<OwnerTabRoutes> | undefined;
  /** Không có venueId = thêm cụm sân mới. */
  OwnerVenueEditor: { venueId?: string } | undefined;
  /** Mua hoặc gia hạn gói VIP cho một cụm sân đã duyệt. */
  OwnerVip: { venueId: string; name: string };
  Admin: NavigatorScreenParams<AdminTabRoutes> | undefined;
  AdminVenueReview: { venueId: string };
};
