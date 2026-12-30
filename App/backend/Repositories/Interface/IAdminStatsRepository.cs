namespace DatSan.Api.Repositories.Interface;

/// <summary>Status: confirmed | completed | cancelled (chỉ những booking đã hủy sau khi trả tiền).</summary>
public sealed record StatsBookingRow(
    long Id, long VenueId, string VenueName, string OwnerName, string Sport,
    DateTimeOffset StartAt, DateTimeOffset EndAt, string Status, long Price);

public sealed record StatsPaymentRow(long Amount, long Commission, DateTimeOffset PaidAt);

public sealed record StatsUserRow(string Role, DateTimeOffset CreatedAt);

public interface IAdminStatsRepository
{
    /// <summary>
    /// Booking có start_at trong [from, to): confirmed/completed, cùng các booking cancelled đã có payment
    /// refund_pending/refunded (hủy sau khi trả tiền). Giữ chỗ chưa trả và giữ chỗ hết hạn không lấy.
    /// </summary>
    Task<IReadOnlyList<StatsBookingRow>> GetBookingsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Payment đặt sân 'paid' có paid_at trong [from, to).</summary>
    Task<IReadOnlyList<StatsPaymentRow>> GetPaidPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Payment mua VIP 'paid' có paid_at trong [from, to). Commission = toàn bộ số tiền.</summary>
    Task<IReadOnlyList<StatsPaymentRow>> GetPaidVipPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Tài khoản player/owner tạo trong [from, to).</summary>
    Task<IReadOnlyList<StatsUserRow>> GetNewUsersAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
