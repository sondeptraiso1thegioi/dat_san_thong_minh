import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { OwnerVipOverview, VipCheckout, VipPaymentStatus, VipPlan, VipPlanInput } from '../types/vip';

function data<T>(response: { data?: ApiResponse<T> }, message: string): T {
  const value = response.data?.data;
  if (value === undefined || value === null) throw new Error(message);
  return value;
}

/** Gói VIP: chủ sân mua cho cụm sân (thanh toán qua cổng giả lập như đặt sân), admin quản lý gói. */
export const vipService = {
  async getOverview(venueId: string): Promise<OwnerVipOverview> {
    const result = data(await axiosClient.get<ApiResponse<OwnerVipOverview>>(`/owner/venues/${encodeURIComponent(venueId)}/vip`), 'Thông tin VIP không hợp lệ.');
    if (!Array.isArray(result.plans) || !Array.isArray(result.purchases)) throw new Error('Thông tin VIP không hợp lệ.');
    return result;
  },

  async purchase(venueId: string, planId: string): Promise<VipCheckout> {
    const result = data(await axiosClient.post<ApiResponse<VipCheckout>>(`/owner/venues/${encodeURIComponent(venueId)}/vip`, { planId }), 'Hóa đơn VIP không hợp lệ.');
    if (!result.billId || !result.qrUrl) throw new Error('Hóa đơn VIP không hợp lệ.');
    return result;
  },

  async getPayment(paymentId: string): Promise<VipPaymentStatus> {
    return data(await axiosClient.get<ApiResponse<VipPaymentStatus>>(`/owner/vip/payments/${encodeURIComponent(paymentId)}`), 'Trạng thái thanh toán không hợp lệ.');
  },

  async listPlans(): Promise<VipPlan[]> {
    const list = data(await axiosClient.get<ApiResponse<VipPlan[]>>('/admin/vip-plans'), 'Danh sách gói VIP không hợp lệ.');
    if (!Array.isArray(list)) throw new Error('Danh sách gói VIP không hợp lệ.');
    return list;
  },

  async savePlan(id: string | null, input: VipPlanInput): Promise<VipPlan> {
    const response = id
      ? await axiosClient.put<ApiResponse<VipPlan>>(`/admin/vip-plans/${encodeURIComponent(id)}`, input)
      : await axiosClient.post<ApiResponse<VipPlan>>('/admin/vip-plans', input);
    return data(response, 'Kết quả lưu gói VIP không hợp lệ.');
  },
};
