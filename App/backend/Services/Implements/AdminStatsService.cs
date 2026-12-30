using System.Globalization;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;

namespace DatSan.Api.Services.Implements;

public sealed class AdminStatsService(IAdminStatsRepository stats, TimeProvider clock) : IAdminStatsService
{
    public const int MaxDays = 366;

    public async Task<AdminStatsResponse> GetTrafficAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var end = to ?? BookingRules.Today(now);
        var start = from ?? end.AddDays(-29);
        if (start > end) throw new ApiException(400, "INVALID_RANGE", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        if (end.DayNumber - start.DayNumber + 1 > MaxDays)
            throw new ApiException(400, "INVALID_RANGE", $"Chỉ xem được tối đa {MaxDays} ngày một lần.");

        var rangeStart = BookingRules.SlotStart(start, 0);
        var rangeEnd = BookingRules.SlotStart(end, 0).AddDays(1);
        var bookings = await stats.GetBookingsAsync(rangeStart, rangeEnd, cancellationToken);
        var payments = await stats.GetPaidPaymentsAsync(rangeStart, rangeEnd, cancellationToken);
        var users = await stats.GetNewUsersAsync(rangeStart, rangeEnd, cancellationToken);
        var vipPayments = await stats.GetPaidVipPaymentsAsync(rangeStart, rangeEnd, cancellationToken);

        var played = bookings.Where(b => b.Status is "confirmed" or "completed")
            .Select(b => (Row: b, Local: VietnamTime.ToLocal(b.StartAt), Hours: Hours(b))).ToList();

        var totals = new AdminStatsTotalsDto(
            played.Count, played.Sum(x => x.Hours), payments.Sum(p => p.Amount), payments.Sum(p => p.Commission), payments.Count,
            bookings.Count(b => b.Status == "cancelled"),
            users.Count(u => u.Role == "player"), users.Count(u => u.Role == "owner"),
            vipPayments.Sum(p => p.Amount), vipPayments.Count);

        var playedByDay = played.ToLookup(x => DateOnly.FromDateTime(x.Local.DateTime));
        var paidByDay = payments.ToLookup(p => DateOnly.FromDateTime(VietnamTime.ToLocal(p.PaidAt).DateTime));
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(i => start.AddDays(i))
            .Select(d => new AdminStatsDayDto(d, playedByDay[d].Count(), playedByDay[d].Sum(x => x.Hours),
                paidByDay[d].Sum(p => p.Amount), paidByDay[d].Sum(p => p.Commission)))
            .ToList();

        var perHour = new int[24];
        foreach (var (_, local, hours) in played)
            for (var k = 0; k < hours; k++) perHour[(local.Hour + k) % 24]++;
        var hoursDto = Enumerable.Range(0, 24).Select(h => new AdminStatsHourDto(h, perHour[h])).ToList();

        var venues = played.GroupBy(x => x.Row.VenueId)
            .Select(g => new AdminStatsVenueDto(Id(g.Key), g.First().Row.VenueName, g.First().Row.OwnerName,
                g.Count(), g.Sum(x => x.Hours), g.Sum(x => x.Row.Price)))
            .OrderByDescending(v => v.Bookings).ThenByDescending(v => v.Amount).ThenBy(v => v.VenueName, VenueCards.NameOrder)
            .ToList();
        var sports = played.GroupBy(x => x.Row.Sport)
            .Select(g => new AdminStatsSportDto(g.Key, g.Count(), g.Sum(x => x.Hours)))
            .OrderByDescending(s => s.Bookings).ThenBy(s => s.Sport, StringComparer.Ordinal)
            .ToList();

        return new AdminStatsResponse(start, end, totals, days, hoursDto, venues, sports, now);
    }

    private static int Hours(StatsBookingRow b) => Math.Max(1, (int)Math.Round((b.EndAt - b.StartAt).TotalHours));
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
