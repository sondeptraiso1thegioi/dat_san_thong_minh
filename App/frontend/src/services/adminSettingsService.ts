import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { AdminSettings, AdminSettingsResponse } from '../types/adminSettings';

function read(response: { data?: ApiResponse<AdminSettingsResponse> }): AdminSettingsResponse {
  const result = response.data?.data;
  if (!result?.settings || !result.defaults) throw new Error('Cấu hình trả về không hợp lệ.');
  return result;
}

export const adminSettingsService = {
  async get(): Promise<AdminSettingsResponse> {
    return read(await axiosClient.get<ApiResponse<AdminSettingsResponse>>('/admin/settings'));
  },
  async save(settings: AdminSettings): Promise<AdminSettingsResponse> {
    return read(await axiosClient.put<ApiResponse<AdminSettingsResponse>>('/admin/settings', settings));
  },
};
