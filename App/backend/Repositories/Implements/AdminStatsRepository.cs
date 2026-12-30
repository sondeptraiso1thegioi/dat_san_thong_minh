using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class AdminStatsRepository(AppDbContext db) : IAdminStatsRepository
{
    public async Task<IReadOnlyList<StatsBookingRow>> GetBookingsAsync(
        DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await (from b in db.Bookings.AsNoTracking()
               join c in db.Courts on b.CourtId equals c.Id
               join v in db.Venues on c.VenueId equals v.Id
               join owner in db.Users on v.OwnerId equals owner.Id
               where b.StartAt >= rangeStart && b.StartAt < rangeEnd
                   && (b.Status == "confirmed" || b.Status == "completed"
                       || (b.Status == "cancelled" && db.Payments.Any(p => p.Type == "booking" && p.BookingId == b.Id
                           && (p.Status == "refund_pending" || p.Status == "refunded"))))
               select new StatsBookingRow(b.Id, v.Id, v.Name, owner.Name, c.Sport, b.StartAt, b.EndAt, b.Status, b.Price))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StatsPaymentRow>> GetPaidPaymentsAsync(
        DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await db.Payments.AsNoTracking()
            .Where(p => p.Type == "booking" && p.Status == "paid" && p.PaidAt >= rangeStart && p.PaidAt < rangeEnd)
            .Select(p => new StatsPaymentRow(p.Amount, p.CommissionAmount, p.PaidAt!.Value))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StatsPaymentRow>> GetPaidVipPaymentsAsync(
        DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await db.Payments.AsNoTracking()
            .Where(p => p.Type == "vip" && p.Status == "paid" && p.PaidAt >= rangeStart && p.PaidAt < rangeEnd)
            .Select(p => new StatsPaymentRow(p.Amount, p.CommissionAmount, p.PaidAt!.Value))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StatsUserRow>> GetNewUsersAsync(
        DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => (u.Role == "player" || u.Role == "owner") && u.CreatedAt >= rangeStart && u.CreatedAt < rangeEnd)
            .Select(u => new StatsUserRow(u.Role, u.CreatedAt))
            .ToListAsync(cancellationToken);
}
