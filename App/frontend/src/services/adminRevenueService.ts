import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { AdminRevenue } from '../types/adminRevenue';

export const adminRevenueService = {
  /** Doanh thu nền tảng; from/to = yyyy-MM-dd (giờ Việt Nam), tính cả hai đầu. */
  async getRevenue(from: string, to: string): Promise<AdminRevenue> {
    const response = await axiosClient.get<ApiResponse<AdminRevenue>>('/admin/revenue', { params: { from, to } });
    const data = response.data?.data;
    if (!data?.totals || !Array.isArray(data.days) || !Array.isArray(data.transactions)) throw new Error('Số liệu doanh thu không hợp lệ.');
    return data;
  },
};
