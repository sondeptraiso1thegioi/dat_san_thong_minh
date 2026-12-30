namespace DatSan.Api.Repositories.Interface;

/// <summary>Đơn đặt sân kèm người đặt, sân con và cụm sân: đủ để xét thời tiết và gửi email cảnh báo.</summary>
public sealed record AlertBooking(
    long BookingId, long UserId, string UserName, string UserEmail, string Status, DateTimeOffset? HoldExpiresAt,
    long CourtId, string CourtName, string Sport, string Environment,
    long VenueId, string VenueName, double Lat, double Lng, DateTimeOffset StartAt, DateTimeOffset EndAt);

public sealed record CourtChoice(long Id, string Name, string Environment);

public enum SwitchCourtResult { Switched, NotFound, NotSwitchable, InvalidCourt, SlotTaken, Busy }

public interface IWeatherAlertRepository
{
    Task<AlertBooking?> GetBookingAsync(long bookingId, CancellationToken cancellationToken);

    /// <summary>Đơn đã xác nhận hoặc đang giữ chỗ còn hạn, ở sân ngoài trời của cụm sân đã duyệt, bắt đầu trong (from, to].</summary>
    Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorAsync(
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Như <see cref="GetUpcomingOutdoorAsync"/> nhưng chỉ đơn của một người chơi (banner trên Trang chủ).</summary>
    Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorForUserAsync(
        long userId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Sân con đang hoạt động của một cụm sân đã duyệt, đúng môn.</summary>
    Task<IReadOnlyList<CourtChoice>> GetActiveCourtsAsync(long venueId, string sport, CancellationToken cancellationToken);

    /// <summary>Sân con nào đang bị đơn khác (đã xác nhận hoặc giữ chỗ còn hạn) chiếm trong [start, end).</summary>
    Task<IReadOnlySet<long>> GetBusyCourtIdsAsync(
        IReadOnlyCollection<long> courtIds, DateTimeOffset start, DateTimeOffset end, long exceptBookingId,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Trong một transaction: khóa sân con mới, kiểm tra đơn còn đổi được, sân mới cùng cụm, cùng môn, có mái che
    /// hoặc trong nhà và còn trống, rồi đổi court_id. Giá giữ nguyên (bảng giá theo cụm sân và môn).
    /// </summary>
    Task<SwitchCourtResult> SwitchCourtAsync(
        long bookingId, long userId, long newCourtId, DateTimeOffset now, CancellationToken cancellationToken);
}
