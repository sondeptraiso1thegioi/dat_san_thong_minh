import { CourtEnvironment, Sport, VenueCard } from './player';

/** free = còn trống, booked = đã có người đặt/giữ chỗ, past = đã qua, unpriced = chủ sân chưa đặt giá. */
export type SlotState = 'free' | 'booked' | 'past' | 'unpriced';

export interface SlotCell {
  hour: number;
  price: number | null;
  state: SlotState;
}

export interface CourtSchedule {
  id: string;
  name: string;
  sport: Sport;
  environment: CourtEnvironment;
  slots: SlotCell[];
}

export interface VenueDetail {
  venue: VenueCard;
  description: string | null;
  photos: string[];
  /** yyyy-MM-dd theo giờ Việt Nam. */
  date: string;
  maxDate: string;
  /** Giờ bắt đầu nằm trong giờ mở cửa, giống nhau cho mọi sân con. */
  hours: number[];
  maxHours: number;
  holdMinutes: number;
  serverNow: string;
  courts: CourtSchedule[];
}

export interface CreateHoldInput {
  courtId: string;
  date: string;
  startHour: number;
  hours: number;
  /** Đặt từ gợi ý AI: booking lưu source = 'ai'. */
  suggestionLogId?: string;
}

/** expired = giữ chỗ đã hết hạn nhưng chưa thanh toán. */
export type BookingStatus = 'pending' | 'expired' | 'confirmed' | 'cancelled' | 'completed';

export interface BookingDetail {
  id: string;
  status: BookingStatus;
  venueId: string;
  venueName: string;
  venueAddress: string;
  lat: number;
  lng: number;
  courtName: string;
  sport: Sport;
  environment: CourtEnvironment;
  startAt: string;
  endAt: string;
  hours: number;
  price: number;
  holdExpiresAt: string | null;
  cancelReason: string | null;
  createdAt: string;
  /** Giờ máy chủ lúc trả lời, để đếm ngược không phụ thuộc đồng hồ điện thoại. */
  serverNow: string;
  paymentStatus: string | null;
  canCancel: boolean;
  cancellationInfo: string | null;
}

export type BookingListView = 'all' | 'upcoming' | 'history';

export interface BookingListItem {
  id: string;
  status: BookingStatus;
  venueId: string;
  venueName: string;
  venueAddress: string;
  courtName: string;
  sport: Sport;
  environment: CourtEnvironment;
  startAt: string;
  endAt: string;
  hours: number;
  price: number;
  holdExpiresAt: string | null;
  cancelReason: string | null;
  createdAt: string;
  paymentStatus: string | null;
  canCancel: boolean;
  cancellationInfo: string | null;
}

export interface BookingListResponse {
  items: BookingListItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  view: BookingListView;
  serverNow: string;
}

export type WeatherConditionCode = 'rain' | 'hot' | 'windy' | 'nice' | 'unknown';

/** Sân con có mái che / trong nhà còn trống đúng khung giờ, cùng cụm sân và cùng môn: đổi miễn phí, giữ nguyên giá. */
export interface SwitchOption {
  courtId: string;
  courtName: string;
  environment: CourtEnvironment;
}

/** Thời tiết lúc chơi của đơn sân ngoài trời; alert = true khi mưa, nắng nóng hoặc gió mạnh. */
export interface WeatherAlert {
  alert: boolean;
  condition: WeatherConditionCode;
  title: string;
  message: string;
  rainProb: number | null;
  tempC: number | null;
  windKmh: number | null;
  uvIndex: number | null;
  /** Thời tiết đang giả lập để demo (chỉ khi backend chạy Development). */
  simulated: boolean;
  options: SwitchOption[];
}

/** Một dòng cảnh báo trên Trang chủ (đơn sân ngoài trời trong 3 ngày tới gặp thời tiết xấu). */
export interface PlayerWeatherAlert {
  bookingId: string;
  venueName: string;
  courtName: string;
  sport: Sport;
  startAt: string;
  condition: WeatherConditionCode;
  title: string;
  /** Ví dụ "Khả năng mưa 80%". */
  detail: string;
  /** Số sân có mái che / trong nhà còn trống để đổi. */
  options: number;
  simulated: boolean;
}
