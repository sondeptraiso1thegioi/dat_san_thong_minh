using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class WeatherAlertRepository(AppDbContext db) : IWeatherAlertRepository
{
    private const int BookingOverlapError = 51001; // trg_bookings_no_overlap
    private const int DeadlockError = 1205;

    // Lọc trước rồi mới tạo AlertBooking: EF không dịch được điều kiện trên đối tượng tạo bằng constructor.
    private IQueryable<AlertBooking> Query(Func<IQueryable<Models.Booking>, IQueryable<Models.Booking>> filter) =>
        from b in filter(db.Bookings.AsNoTracking())
        join u in db.Users.AsNoTracking() on b.UserId equals u.Id
        select new AlertBooking(
            b.Id, b.UserId, u.Name, u.Email, b.Status, b.HoldExpiresAt,
            b.CourtId, b.Court!.Name, b.Court.Sport, b.Court.Environment,
            b.Court.VenueId, b.Court.Venue!.Name, b.Court.Venue.Lat, b.Court.Venue.Lng, b.StartAt, b.EndAt);

    public Task<AlertBooking?> GetBookingAsync(long bookingId, CancellationToken cancellationToken) =>
        Query(q => q.Where(b => b.Id == bookingId)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorAsync(
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Query(q => q
                .Where(b => b.StartAt > from && b.StartAt <= to
                    && b.Court!.Environment == "outdoor" && b.Court.Venue!.Status == "approved"
                    && (b.Status == "confirmed" || (b.Status == "pending" && b.HoldExpiresAt > now))))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorForUserAsync(
        long userId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Query(q => q
                .Where(b => b.UserId == userId && b.StartAt > from && b.StartAt <= to
                    && b.Court!.Environment == "outdoor" && b.Court.Venue!.Status == "approved"
                    && (b.Status == "confirmed" || (b.Status == "pending" && b.HoldExpiresAt > now))))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CourtChoice>> GetActiveCourtsAsync(long venueId, string sport, CancellationToken cancellationToken) =>
        await db.Courts.AsNoTracking()
            .Where(c => c.VenueId == venueId && c.Sport == sport && c.IsActive && c.Venue!.Status == "approved")
            .OrderBy(c => c.Id)
            .Select(c => new CourtChoice(c.Id, c.Name, c.Environment))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<long>> GetBusyCourtIdsAsync(
        IReadOnlyCollection<long> courtIds, DateTimeOffset start, DateTimeOffset end, long exceptBookingId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = courtIds.ToList();
        var busy = await db.Bookings.AsNoTracking()
            .Where(b => ids.Contains(b.CourtId) && b.Id != exceptBookingId && b.StartAt < end && start < b.EndAt
                && (b.Status == "confirmed" || (b.Status == "pending" && b.HoldExpiresAt > now)))
            .Select(b => b.CourtId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return busy.ToHashSet();
    }

    public async Task<SwitchCourtResult> SwitchCourtAsync(
        long bookingId, long userId, long newCourtId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Khóa sân con mới như khi giữ chỗ: hai người cùng nhắm một sân sẽ đi lần lượt.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT id FROM dbo.courts WITH (UPDLOCK, HOLDLOCK) WHERE id = {newCourtId}", cancellationToken);

            var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId && b.UserId == userId, cancellationToken);
            if (booking is null) return SwitchCourtResult.NotFound;
            var active = booking.Status == "confirmed" || (booking.Status == "pending" && booking.HoldExpiresAt > now);
            if (!active || booking.StartAt <= now) return SwitchCourtResult.NotSwitchable;

            var current = await db.Courts.AsNoTracking().FirstAsync(c => c.Id == booking.CourtId, cancellationToken);
            var target = await db.Courts.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == newCourtId && c.IsActive && c.Venue!.Status == "approved", cancellationToken);
            if (target is null || !WeatherAlertRules.CanSwitchTo(current.Id, current.VenueId, current.Sport,
                    target.Id, target.VenueId, target.Sport, target.Environment))
                return SwitchCourtResult.InvalidCourt;

            // Trigger chống chồng giờ coi mọi booking 'pending' là đang chiếm sân, kể cả giữ chỗ đã quá hạn.
            await db.Bookings
                .Where(b => b.CourtId == newCourtId && b.Status == "pending" && (b.HoldExpiresAt == null || b.HoldExpiresAt <= now))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(b => b.Status, "cancelled")
                    .SetProperty(b => b.CancelReason, BookingRules.ExpiredHoldReason), cancellationToken);

            var taken = await db.Bookings.AnyAsync(b => b.CourtId == newCourtId && b.Id != bookingId
                && b.StartAt < booking.EndAt && booking.StartAt < b.EndAt
                && (b.Status == "confirmed" || b.Status == "pending"), cancellationToken);
            if (taken) return SwitchCourtResult.SlotTaken; // Transaction tự rollback khi dispose.

            booking.CourtId = newCourtId;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return SwitchCourtResult.Switched;
        }
        catch (Exception error) when (SqlNumber(error) is BookingOverlapError or DeadlockError)
        {
            return SqlNumber(error) == DeadlockError ? SwitchCourtResult.Busy : SwitchCourtResult.SlotTaken;
        }
    }

    private static int? SqlNumber(Exception error) =>
        (error as SqlException ?? error.InnerException as SqlException)?.Number;
}
