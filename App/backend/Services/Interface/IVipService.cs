using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

/// <summary>Gói VIP: chủ sân mua cho cụm sân, admin quản lý gói, cổng thanh toán báo kết quả.</summary>
public interface IVipService
{
    Task<OwnerVipOverviewDto> GetOverviewAsync(long ownerId, long venueId, CancellationToken cancellationToken);
    Task<VipCheckoutResponse> StartPurchaseAsync(long ownerId, long venueId, VipPurchaseRequest request, CancellationToken cancellationToken);
    Task<VipPaymentStatusDto> GetPaymentStatusAsync(long ownerId, long paymentId, CancellationToken cancellationToken);

    /// <summary>Callback đã ký của cổng giả lập cho đơn VIP; gọi lặp lại vẫn an toàn.</summary>
    Task<PaymentCallbackResult> HandleCallbackAsync(PaymentCallbackRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<VipPlanDto>> ListPlansAsync(CancellationToken cancellationToken);
    Task<VipPlanDto> CreatePlanAsync(VipPlanInput input, CancellationToken cancellationToken);
    Task<VipPlanDto> UpdatePlanAsync(long planId, VipPlanInput input, CancellationToken cancellationToken);
}
