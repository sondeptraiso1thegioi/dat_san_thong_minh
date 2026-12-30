import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { GeocodeResult } from '../types/geocode';

/** Tìm tọa độ theo địa chỉ (backend gọi Nominatim/OpenStreetMap thay cho app, có giới hạn lượt). */
export const geocodeService = {
  async search(query: string): Promise<GeocodeResult[]> {
    const response = await axiosClient.get<ApiResponse<GeocodeResult[]>>('/geocode', { params: { q: query } });
    return Array.isArray(response.data?.data) ? response.data.data : [];
  },
};
