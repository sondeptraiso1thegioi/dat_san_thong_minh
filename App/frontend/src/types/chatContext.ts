import { Sport } from './player';

/** Yêu cầu khách đã nhắn với Zalo OA, Mini App đọc lại theo mã ?ctx= (GET /api/chat/context/{mã}). */
export interface ChatLaunchContext {
  /** Các tin nhắn gần đây của khách, nối bằng " · ". */
  text: string;
  sport: Sport | null;
  date: string | null;
  time: string | null;
  radiusKm: number | null;
  /** Khách nói "giờ nào cũng được": gợi ý giờ gần nhất còn trống. */
  anyTime: boolean;
  summary: string;
  createdAt: string;
  expiresAt: string;
}
