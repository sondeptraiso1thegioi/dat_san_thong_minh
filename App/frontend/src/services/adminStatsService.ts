import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { AdminStats } from '../types/adminStats';

export const adminStatsService = {
  /** Lưu lượng đặt sân; from/to = yyyy-MM-dd (giờ Việt Nam), tính cả hai đầu. */
  async getTraffic(from: string, to: string): Promise<AdminStats> {
    const response = await axiosClient.get<ApiResponse<AdminStats>>('/admin/stats/traffic', { params: { from, to } });
    const stats = response.data?.data;
    if (!stats?.totals || !Array.isArray(stats.days) || !Array.isArray(stats.hours)) throw new Error('Số liệu thống kê không hợp lệ.');
    return stats;
  },
};
