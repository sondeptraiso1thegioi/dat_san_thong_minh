import axiosClient from '../api/axiosClient';
import { ApiResponse, AuthSession, Profile, ProfileUpdate } from '../types/auth';

/** Hồ sơ và mật khẩu của người đang đăng nhập. */
export const accountService = {
  async getProfile(): Promise<Profile> {
    const response = await axiosClient.get<ApiResponse<Profile>>('/me');
    return response.data.data;
  },

  async updateProfile(update: ProfileUpdate): Promise<Profile> {
    const response = await axiosClient.patch<ApiResponse<Profile>>('/me', {
      name: update.name.trim().replace(/\s+/g, ' '),
      phone: update.phone.trim() || null,
      address: update.address.trim() || null,
      lat: update.lat,
      lng: update.lng,
    });
    return response.data.data;
  },

  /** Trả phiên mới: token cũ (trên mọi thiết bị) không còn dùng được sau khi đổi. */
  async changePassword(currentPassword: string, newPassword: string): Promise<AuthSession> {
    const response = await axiosClient.post<ApiResponse<AuthSession>>('/me/password', { currentPassword, newPassword });
    const session = response.data.data;
    if (!session?.accessToken || !session.user) throw new Error('Phiên đăng nhập trả về không hợp lệ.');
    return session;
  },
};
