using System.Globalization;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;

namespace DatSan.Api.Services.Implements;

/// <summary>Doanh thu của nền tảng (admin): hoa hồng đặt sân + bán gói VIP, theo ngày, cụm sân và gói.</summary>
public sealed class AdminRevenueService(IAdminRevenueRepository revenue, TimeProvider clock) : IAdminRevenueService
{
    public const int MaxDays = 366;
    public const int MaxTransactions = 200;

    public async Task<AdminRevenueResponse> GetRevenueAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var end = to ?? BookingRules.Today(now);
        var start = from ?? end.AddDays(-29);
        if (start > end) throw new ApiException(400, "INVALID_RANGE", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        if (end.DayNumber - start.DayNumber + 1 > MaxDays)
            throw new ApiException(400, "INVALID_RANGE", $"Chỉ xem được tối đa {MaxDays} ngày một lần.");

        var rows = await revenue.GetPaymentsAsync(BookingRules.SlotStart(start, 0), BookingRules.SlotStart(end, 0).AddDays(1), cancellationToken);
        var bookings = rows.Where(r => r.Type == "booking" && r.Status == "paid").ToList();
        var refunds = rows.Where(r => r.Type == "booking" && r.Status != "paid").ToList();
        var vips = rows.Where(r => r.Type == "vip").ToList();
        var counted = bookings.Concat(vips).ToList();

        var totals = new AdminRevenueTotalsDto(
            bookings.Sum(r => r.Commission) + vips.Sum(r => r.Amount), bookings.Sum(r => r.Commission), bookings.Sum(r => r.Amount), bookings.Count,
            vips.Sum(r => r.Amount), vips.Count, refunds.Count, refunds.Sum(r => r.Commission));

        var byDay = counted.ToLookup(r => DateOnly.FromDateTime(VietnamTime.ToLocal(r.PaidAt).DateTime));
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(i => start.AddDays(i))
            .Select(d =>
            {
                var commission = byDay[d].Where(r => r.Type == "booking").Sum(r => r.Commission);
                var vip = byDay[d].Where(r => r.Type == "vip").Sum(r => r.Amount);
                return new AdminRevenueDayDto(d, commission, vip, commission + vip);
            })
            .ToList();

        var venues = counted.GroupBy(r => r.VenueId)
            .Select(g =>
            {
                var commission = g.Where(r => r.Type == "booking").Sum(r => r.Commission);
                var vip = g.Where(r => r.Type == "vip").Sum(r => r.Amount);
                return new AdminRevenueVenueDto(Id(g.Key), g.First().VenueName, g.First().OwnerName,
                    g.Count(r => r.Type == "booking"), commission, vip, commission + vip);
            })
            .OrderByDescending(v => v.Total).ThenBy(v => v.VenueName, VenueCards.NameOrder)
            .ToList();

        var plans = vips.GroupBy(r => r.Detail)
            .Select(g => new AdminRevenuePlanDto(g.Key, g.Count(), g.Sum(r => r.Amount)))
            .OrderByDescending(p => p.Amount).ThenBy(p => p.PlanName, VenueCards.NameOrder)
            .ToList();

        var ordered = rows.OrderByDescending(r => r.PaidAt).ThenByDescending(r => r.PaymentId).ToList();
        var transactions = ordered.Take(MaxTransactions)
            .Select(r => new AdminRevenueTransactionDto(Id(r.PaymentId), r.Type, r.Status, r.VenueName, r.OwnerName, r.Detail, r.Amount,
                r.Type == "vip" ? r.Amount : r.Status == "paid" ? r.Commission : 0, r.PaidAt))
            .ToList();

        return new AdminRevenueResponse(start, end, totals, days, venues, plans, transactions, ordered.Count > MaxTransactions, now);
    }

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
