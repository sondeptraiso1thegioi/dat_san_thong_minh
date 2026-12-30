using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class OwnerReportRepository(AppDbContext db) : IOwnerReportRepository
{
    private static readonly string[] ActiveBookingStatuses = ["pending", "confirmed", "completed"];
    private static readonly string[] ReceivedPaymentStatuses = ["paid", "refund_pending", "refunded"];

    public async Task<IReadOnlyList<OwnerVenueRef>> GetVenuesAsync(long ownerId, CancellationToken cancellationToken) =>
        await db.Venues.AsNoTracking()
            .Where(v => v.OwnerId == ownerId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Select(v => new OwnerVenueRef(v.Id, v.Name, v.Status, v.OpenTime, v.CloseTime))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OwnerCourtRef>> GetCourtsAsync(long venueId, CancellationToken cancellationToken) =>
        await db.Courts.AsNoTracking()
            .Where(c => c.VenueId == venueId)
            .Select(c => new OwnerCourtRef(c.Id, c.Name, c.Sport, c.Environment, c.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OwnerBookingRow>> GetBookingsAsync(
        long ownerId, long? venueId, DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await (from b in db.Bookings.AsNoTracking()
               join c in db.Courts on b.CourtId equals c.Id
               join v in db.Venues on c.VenueId equals v.Id
               join u in db.Users on b.UserId equals u.Id
               where v.OwnerId == ownerId && (venueId == null || v.Id == venueId)
                   && ActiveBookingStatuses.Contains(b.Status) && b.StartAt < rangeEnd && rangeStart < b.EndAt
               orderby b.StartAt
               select new OwnerBookingRow(
                   b.Id, v.Id, v.Name, c.Id, c.Name, c.Sport, b.StartAt, b.EndAt, b.Status, b.Price, b.HoldExpiresAt,
                   u.Name, u.Phone,
                   db.Payments.Where(p => p.Type == "booking" && p.BookingId == b.Id)
                       .OrderByDescending(p => p.Status == "paid" || p.Status == "refund_pending" || p.Status == "refunded")
                       .ThenByDescending(p => p.Id).Select(p => p.Status).FirstOrDefault()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OwnerPaymentRow>> GetPaymentsAsync(
        long ownerId, long? venueId, DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken) =>
        await (from p in db.Payments.AsNoTracking()
               join b in db.Bookings on p.BookingId equals b.Id
               join c in db.Courts on b.CourtId equals c.Id
               join v in db.Venues on c.VenueId equals v.Id
               join u in db.Users on b.UserId equals u.Id
               where p.Type == "booking" && v.OwnerId == ownerId && (venueId == null || v.Id == venueId)
                   && ReceivedPaymentStatuses.Contains(p.Status) && p.PaidAt >= rangeStart && p.PaidAt < rangeEnd
               orderby p.PaidAt descending
               select new OwnerPaymentRow(
                   p.Id, b.Id, v.Id, v.Name, c.Name, c.Sport, u.Name, b.StartAt, b.EndAt,
                   p.Amount, p.CommissionAmount, p.OwnerAmount, p.Status, p.PayoutStatus, p.PaidAt!.Value))
            .ToListAsync(cancellationToken);
}
