import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { OwnerRevenue, OwnerSchedule, OwnerUpcomingBooking } from '../types/ownerReport';

function data<T>(value: T | null | undefined, message: string): T {
  if (value === undefined || value === null) throw new Error(message);
  return value;
}

export const ownerReportService = {
  /** Lưới booking của một cụm sân trong một ngày (yyyy-MM-dd); bỏ trống để backend chọn mặc định. */
  async getSchedule(venueId?: string | null, date?: string): Promise<OwnerSchedule> {
    const params: Record<string, string> = {};
    if (venueId) params.venueId = venueId;
    if (date) params.date = date;
    const response = await axiosClient.get<ApiResponse<OwnerSchedule>>('/owner/bookings/schedule', { params });
    const schedule = data(response.data?.data, 'Lịch đặt sân không hợp lệ.');
    if (!Array.isArray(schedule.courts) || !Array.isArray(schedule.venues)) throw new Error('Lịch đặt sân không hợp lệ.');
    return schedule;
  },

  async getUpcoming(venueId?: string | null, limit = 30): Promise<OwnerUpcomingBooking[]> {
    const params: Record<string, string | number> = { limit };
    if (venueId) params.venueId = venueId;
    const response = await axiosClient.get<ApiResponse<OwnerUpcomingBooking[]>>('/owner/bookings/upcoming', { params });
    const list = data(response.data?.data, 'Danh sách booking không hợp lệ.');
    if (!Array.isArray(list)) throw new Error('Danh sách booking không hợp lệ.');
    return list;
  },

  /** Doanh thu theo ngày thanh toán; from/to = yyyy-MM-dd, venueId bỏ trống = mọi cụm sân. */
  async getRevenue(from: string, to: string, venueId?: string | null): Promise<OwnerRevenue> {
    const params: Record<string, string> = { from, to };
    if (venueId) params.venueId = venueId;
    const response = await axiosClient.get<ApiResponse<OwnerRevenue>>('/owner/revenue', { params });
    const revenue = data(response.data?.data, 'Số liệu doanh thu không hợp lệ.');
    if (!revenue.totals || !Array.isArray(revenue.days)) throw new Error('Số liệu doanh thu không hợp lệ.');
    return revenue;
  },
};
