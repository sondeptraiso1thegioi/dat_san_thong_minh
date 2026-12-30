using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IPaymentService
{
    /// <summary>Tạo (hoặc dùng lại) payment 'pending' cho booking đang giữ chỗ và lấy QR từ cổng giả lập.</summary>
    Task<CheckoutResponse> StartCheckoutAsync(long userId, long bookingId, CancellationToken cancellationToken);

    /// <summary>Xử lý callback đã ký của cổng giả lập; gọi lặp lại vẫn an toàn.</summary>
    Task<PaymentCallbackResult> HandleCallbackAsync(PaymentCallbackRequest request, CancellationToken cancellationToken);
}
