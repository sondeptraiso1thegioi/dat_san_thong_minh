import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { ChatLaunchContext } from '../types/chatContext';

export const chatContextService = {
  /** Lấy yêu cầu khách đã nhắn với OA theo mã ?ctx=. Hết hạn: ApiError 404 CONTEXT_EXPIRED. */
  async get(token: string): Promise<ChatLaunchContext> {
    const response = await axiosClient.get<ApiResponse<ChatLaunchContext>>(`/chat/context/${encodeURIComponent(token)}`);
    const context = response.data?.data;
    if (!context || typeof context.summary !== 'string') throw new Error('Dữ liệu từ khung chat không hợp lệ.');
    return context;
  },
};
