namespace DatSan.Api.Repositories.Interface;

public sealed record OwnerVenueRef(long Id, string Name, string Status, TimeOnly OpenTime, TimeOnly CloseTime);

public sealed record OwnerCourtRef(long Id, string Name, string Sport, string Environment, bool IsActive);

/// <summary>PaymentStatus: payment đã nhận tiền (paid/refund_pending/refunded) nếu có, không thì payment mới nhất.</summary>
public sealed record OwnerBookingRow(
    long Id, long VenueId, string VenueName, long CourtId, string CourtName, string Sport,
    DateTimeOffset StartAt, DateTimeOffset EndAt, string Status, long Price, DateTimeOffset? HoldExpiresAt,
    string PlayerName, string? PlayerPhone, string? PaymentStatus);

public sealed record OwnerPaymentRow(
    long PaymentId, long BookingId, long VenueId, string VenueName, string CourtName, string Sport, string PlayerName,
    DateTimeOffset StartAt, DateTimeOffset EndAt, long Amount, long Commission, long OwnerAmount,
    string Status, string PayoutStatus, DateTimeOffset PaidAt);

/// <summary>Chỉ đọc. Mọi truy vấn đều lọc theo owner_id nên chủ sân không thấy dữ liệu của người khác.</summary>
public interface IOwnerReportRepository
{
    /// <summary>Mọi cụm sân của chủ sân (kể cả chờ duyệt, bị từ chối, đã ẩn), mới nhất trước.</summary>
    Task<IReadOnlyList<OwnerVenueRef>> GetVenuesAsync(long ownerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OwnerCourtRef>> GetCourtsAsync(long venueId, CancellationToken cancellationToken);

    /// <summary>Booking pending/confirmed/completed giao với [from, to) trên cụm sân của chủ sân (venueId null = mọi cụm sân).</summary>
    Task<IReadOnlyList<OwnerBookingRow>> GetBookingsAsync(
        long ownerId, long? venueId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Payment đặt sân đã nhận tiền (paid, refund_pending, refunded) có paid_at trong [from, to).</summary>
    Task<IReadOnlyList<OwnerPaymentRow>> GetPaymentsAsync(
        long ownerId, long? venueId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
