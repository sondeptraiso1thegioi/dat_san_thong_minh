import axios from 'axios';
import axiosClient from '../api/axiosClient';
import { paymentGatewayUrl } from '../api/config';
import { ApiResponse } from '../types/auth';
import { CheckoutResult } from '../types/payment';

export const paymentService = {
  /** Tạo (hoặc lấy lại) hóa đơn và mã QR cho booking đang giữ chỗ. */
  async startCheckout(bookingId: string): Promise<CheckoutResult> {
    const response = await axiosClient.post<ApiResponse<CheckoutResult>>(`/player/bookings/${encodeURIComponent(bookingId)}/payment`);
    const result = response.data?.data;
    if (!result?.billId || !result.qrUrl) throw new Error('Hóa đơn thanh toán không hợp lệ.');
    return result;
  },

  /**
   * Chỉ dùng để demo: giả lập khách đã quét QR (hoặc thanh toán thất bại). App gọi thẳng cổng giả lập,
   * cổng tự ký và báo kết quả về backend — giống nút "Giả lập KH đã quét QR" của Cinema.
   */
  async simulate(billId: string, success: boolean): Promise<void> {
    try {
      await axios.post(`${paymentGatewayUrl}/user-pay`, { billId, success }, { timeout: 15000 });
    } catch (error) {
      if (axios.isAxiosError(error)) {
        const message = (error.response?.data as { message?: string } | undefined)?.message;
        throw new Error(message ?? 'Không kết nối được cổng thanh toán giả lập (cổng 5110). Kiểm tra cổng đã chạy chưa.');
      }
      throw error;
    }
  },
};
