import axiosClient from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { AdminPayoutList, AdminPayoutResult, AdminRefundList } from '../types/adminFinance';

function data<T>(value: T | null | undefined, message: string): T {
  if (value === undefined || value === null) throw new Error(message);
  return value;
}

export const adminFinanceService = {
  async listRefunds(status: 'refund_pending' | 'refunded'): Promise<AdminRefundList> {
    const response = await axiosClient.get<ApiResponse<AdminRefundList>>('/admin/finance/refunds', { params: { status } });
    const list = data(response.data?.data, 'Danh sách hoàn tiền không hợp lệ.');
    if (!Array.isArray(list.items)) throw new Error('Danh sách hoàn tiền không hợp lệ.');
    return list;
  },

  /** Đánh dấu đã chuyển tiền trả người chơi (refund_pending → refunded). */
  async completeRefund(paymentId: string): Promise<void> {
    await axiosClient.post(`/admin/finance/refunds/${encodeURIComponent(paymentId)}/complete`);
  },

  async listPayouts(): Promise<AdminPayoutList> {
    const response = await axiosClient.get<ApiResponse<AdminPayoutList>>('/admin/finance/payouts');
    const list = data(response.data?.data, 'Danh sách chuyển tiền không hợp lệ.');
    if (!Array.isArray(list.owners)) throw new Error('Danh sách chuyển tiền không hợp lệ.');
    return list;
  },

  /** Đánh dấu đã chuyển tiền cho chủ sân với đúng các khoản đã chọn. */
  async payOwner(ownerId: string, paymentIds: string[]): Promise<AdminPayoutResult> {
    const response = await axiosClient.post<ApiResponse<AdminPayoutResult>>(`/admin/finance/payouts/${encodeURIComponent(ownerId)}/pay`, { paymentIds });
    return data(response.data?.data, 'Kết quả chuyển tiền không hợp lệ.');
  },
};
