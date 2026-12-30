using DatSan.Api.Models;

namespace DatSan.Api.Repositories.Interface;

public sealed record RefundRow(
    long PaymentId, long BookingId, long Amount, string Status,
    string PlayerName, string? PlayerPhone, string PlayerEmail,
    string VenueName, string OwnerName, string CourtName, string Sport,
    DateTimeOffset StartAt, DateTimeOffset EndAt, string? CancelReason, DateTimeOffset PaidAt,
    string OrderId, string? TransactionNo);

/// <summary>Payment đặt sân đã thanh toán, đang chờ chuyển tiền cho chủ sân (status 'paid', payout_status 'pending').</summary>
public sealed record PayoutRow(
    long PaymentId, long BookingId, long OwnerId, string OwnerName, string OwnerEmail, string? OwnerPhone,
    string VenueName, string CourtName, string Sport, string PlayerName,
    DateTimeOffset StartAt, DateTimeOffset EndAt, long Amount, long Commission, long OwnerAmount, DateTimeOffset PaidAt);

public interface IAdminFinanceRepository
{
    /// <summary>Payment đặt sân theo trạng thái hoàn tiền: 'refund_pending' hoặc 'refunded'.</summary>
    Task<IReadOnlyList<RefundRow>> ListRefundsAsync(string status, CancellationToken cancellationToken);

    /// <summary>Payment đặt sân, được theo dõi để sửa; null nếu không có.</summary>
    Task<Payment?> GetBookingPaymentAsync(long paymentId, CancellationToken cancellationToken);

    /// <summary>Các khoản chờ chuyển tiền; ownerId null = mọi chủ sân.</summary>
    Task<IReadOnlyList<PayoutRow>> ListPendingPayoutsAsync(long? ownerId, CancellationToken cancellationToken);

    /// <summary>Các payment theo id, được theo dõi để sửa.</summary>
    Task<IReadOnlyList<Payment>> GetPaymentsAsync(IReadOnlyCollection<long> paymentIds, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
