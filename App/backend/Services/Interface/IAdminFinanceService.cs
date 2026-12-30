using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

/// <summary>Đối soát tiền của admin (F14): hoàn tiền cho người chơi và chuyển tiền cho chủ sân. Tiền chuyển ngoài app; app chỉ ghi trạng thái.</summary>
public interface IAdminFinanceService
{
    Task<AdminRefundListResponse> ListRefundsAsync(string? status, CancellationToken cancellationToken);

    /// <summary>refund_pending → refunded sau khi admin đã chuyển tiền trả người chơi.</summary>
    Task<AdminRefundResult> CompleteRefundAsync(long paymentId, CancellationToken cancellationToken);

    Task<AdminPayoutListResponse> ListPayoutsAsync(CancellationToken cancellationToken);

    /// <summary>payout_status pending → paid cho đúng các khoản đã chọn của một chủ sân; chỉ khoản đã chơi xong.</summary>
    Task<AdminPayoutResult> PayOwnerAsync(long ownerId, AdminPayoutRequest request, CancellationToken cancellationToken);
}
