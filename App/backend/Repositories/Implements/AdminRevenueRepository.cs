using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class AdminRevenueRepository(AppDbContext db) : IAdminRevenueRepository
{
    private static readonly string[] BookingStatuses = ["paid", "refund_pending", "refunded"];

    public async Task<IReadOnlyList<RevenuePaymentRow>> GetPaymentsAsync(
        DateTimeOffset rangeStart, DateTimeOffset rangeEnd, CancellationToken cancellationToken)
    {
        var bookings = await (from p in db.Payments.AsNoTracking()
                              join b in db.Bookings on p.BookingId equals (long?)b.Id
                              join c in db.Courts on b.CourtId equals c.Id
                              join v in db.Venues on c.VenueId equals v.Id
                              join o in db.Users on v.OwnerId equals o.Id
                              where p.Type == "booking" && BookingStatuses.Contains(p.Status)
                                  && p.PaidAt >= rangeStart && p.PaidAt < rangeEnd
                              select new RevenuePaymentRow(p.Id, p.Type, p.Status, p.Amount, p.CommissionAmount, p.PaidAt!.Value,
                                  v.Id, v.Name, o.Name, c.Name))
            .ToListAsync(cancellationToken);
        var vips = await (from p in db.Payments.AsNoTracking()
                          join s in db.VipSubscriptions on p.VipSubscriptionId equals (long?)s.Id
                          join plan in db.VipPlans on s.PlanId equals plan.Id
                          join v in db.Venues on s.VenueId equals v.Id
                          join o in db.Users on v.OwnerId equals o.Id
                          where p.Type == "vip" && p.Status == "paid" && p.PaidAt >= rangeStart && p.PaidAt < rangeEnd
                          select new RevenuePaymentRow(p.Id, p.Type, p.Status, p.Amount, p.CommissionAmount, p.PaidAt!.Value,
                              v.Id, v.Name, o.Name, plan.Name))
            .ToListAsync(cancellationToken);
        return [.. bookings, .. vips];
    }
}
