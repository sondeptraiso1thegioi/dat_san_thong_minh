import axiosClient, { ApiError } from '../api/axiosClient';
import { ApiResponse } from '../types/auth';
import { ParsedQuery, RecommendationRequest, RecommendationResponse } from '../types/recommendation';

/** Câu chưa đủ để gợi ý (thường là thiếu môn): kèm những gì đã hiểu để mở form điền tiếp. */
export class NeedMoreInfoError extends Error {
  constructor(message: string, public readonly parsed: ParsedQuery | null) {
    super(message);
    this.name = 'NeedMoreInfoError';
  }
}

export const recommendationService = {
  async recommend(request: RecommendationRequest): Promise<RecommendationResponse> {
    try {
      const response = await axiosClient.post<ApiResponse<RecommendationResponse>>('/recommendations', request);
      const result = response.data?.data;
      if (!result || !Array.isArray(result.items)) throw new Error('Kết quả gợi ý không hợp lệ.');
      return result;
    } catch (error) {
      if (error instanceof ApiError && error.code === 'NEED_MORE_INFO') {
        const details = error.details as { parsed?: ParsedQuery } | undefined;
        throw new NeedMoreInfoError(error.message, details?.parsed ?? null);
      }
      throw error;
    }
  },
};
