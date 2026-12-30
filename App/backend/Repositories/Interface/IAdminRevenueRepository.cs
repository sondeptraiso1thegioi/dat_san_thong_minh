namespace DatSan.Api.Repositories.Interface;

/// <summary>Type: booking | vip. Detail: tên sân con (đặt sân) hoặc tên gói (VIP).</summary>
public sealed record RevenuePaymentRow(
    long PaymentId, string Type, string Status, long Amount, long Commission, DateTimeOffset PaidAt,
    long VenueId, string VenueName, string OwnerName, string Detail);

public interface IAdminRevenueRepository
{
    /// <summary>
    /// Payment có paid_at trong [from, to): đặt sân ở trạng thái paid/refund_pending/refunded và VIP đã paid,
    /// kèm cụm sân, chủ sân, sân con hoặc gói.
    /// </summary>
    Task<IReadOnlyList<RevenuePaymentRow>> GetPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
