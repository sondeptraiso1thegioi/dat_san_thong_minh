using System.Globalization;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;

namespace DatSan.Api.Services.Implements;

public sealed class OwnerReportService(IOwnerReportRepository reports, TimeProvider clock) : IOwnerReportService
{
    public const int MaxRevenueDays = 366;
    public const int MaxTransactions = 300;
    public const int PastScheduleDays = 365;
    private static readonly string[] SportOrder = ["tennis", "pickleball", "badminton", "table_tennis"];

    public async Task<OwnerScheduleResponse> GetScheduleAsync(
        long ownerId, long? venueId, DateOnly? date, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = BookingRules.Today(now);
        var day = date ?? today;
        if (day < today.AddDays(-PastScheduleDays) || day > today.AddDays(BookingRules.MaxDaysAhead))
            throw new ApiException(400, "INVALID_DATE",
                $"Chỉ xem được lịch trong {PastScheduleDays} ngày trước và {BookingRules.MaxDaysAhead} ngày tới.");

        var venues = await reports.GetVenuesAsync(ownerId, cancellationToken);
        var options = venues.Select(Option).ToList();
        if (venues.Count == 0)
            return new OwnerScheduleResponse(options, null, day, [], [], new OwnerScheduleSummaryDto(0, 0, 0, 0, 0), now);

        var venue = venueId is long id
            ? venues.FirstOrDefault(v => v.Id == id) ?? throw VenueNotFound()
            : venues.FirstOrDefault(v => v.Status == "approved") ?? venues[0];

        var dayStart = BookingRules.SlotStart(day, 0);
        var bookings = (await reports.GetBookingsAsync(ownerId, venue.Id, dayStart, dayStart.AddDays(1), cancellationToken))
            .Where(b => BookingRules.EffectiveStatus(b.Status, b.HoldExpiresAt, now) != "expired")
            .ToList();
        var courts = (await reports.GetCourtsAsync(venue.Id, cancellationToken))
            .Where(c => c.IsActive || bookings.Any(b => b.CourtId == c.Id)) // Sân con đã ngừng chỉ hiện khi còn booking hôm đó.
            .OrderBy(c => SportRank(c.Sport)).ThenBy(c => c.Name, VenueCards.NameOrder).ToList();

        var hours = Enumerable.Range(0, 24)
            .Where(h => SlotPricing.WithinOpeningHours(venue.OpenTime, venue.CloseTime, h, 1)).ToHashSet();
        var mapped = bookings.Select(b => (Row: b, Dto: ToSchedule(b, day))).ToList();
        foreach (var (_, dto) in mapped) // Giờ mở cửa đổi sau khi đã có booking: vẫn hiện đủ giờ của booking.
            for (var h = dto.StartHour; h < dto.StartHour + dto.Hours && h < 24; h++) hours.Add(h);
        var orderedHours = hours.Order().ToList();

        var schedule = courts.Select(c => new OwnerScheduleCourtDto(
            Id(c.Id), c.Name, c.Sport, c.Environment, c.IsActive,
            mapped.Where(x => x.Row.CourtId == c.Id).Select(x => x.Dto).OrderBy(x => x.StartHour).ToList())).ToList();
        var summary = new OwnerScheduleSummaryDto(
            mapped.Count,
            mapped.Sum(x => x.Dto.Hours),
            orderedHours.Count * courts.Count(c => c.IsActive),
            mapped.Where(x => x.Dto.Status is "confirmed" or "completed").Sum(x => x.Dto.Price),
            mapped.Count(x => x.Dto.Status == "pending"));
        return new OwnerScheduleResponse(options, Id(venue.Id), day, orderedHours, schedule, summary, now);
    }

    public async Task<IReadOnlyList<OwnerUpcomingBookingDto>> GetUpcomingAsync(
        long ownerId, long? venueId, int? limit, CancellationToken cancellationToken)
    {
        var take = limit ?? 20;
        if (take is < 1 or > 50) throw new ApiException(400, "INVALID_LIMIT", "Số lượng phải từ 1 đến 50.");
        if (venueId is long id && (await reports.GetVenuesAsync(ownerId, cancellationToken)).All(v => v.Id != id))
            throw VenueNotFound();

        var now = clock.GetUtcNow();
        var rows = await reports.GetBookingsAsync(ownerId, venueId, now, now.AddDays(BookingRules.MaxDaysAhead + 1), cancellationToken);
        return rows
            .Where(b => b.EndAt > now && BookingRules.EffectiveStatus(b.Status, b.HoldExpiresAt, now) != "expired")
            .OrderBy(b => b.StartAt).Take(take)
            .Select(b => new OwnerUpcomingBookingDto(
                Id(b.Id), Id(b.VenueId), b.VenueName, b.CourtName, b.Sport, b.StartAt, b.EndAt, b.Status, b.Price,
                b.PaymentStatus, b.PlayerName, b.PlayerPhone))
            .ToList();
    }

    public async Task<OwnerRevenueResponse> GetRevenueAsync(
        long ownerId, DateOnly? from, DateOnly? to, long? venueId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = BookingRules.Today(now);
        var end = to ?? today;
        var start = from ?? end.AddDays(-29);
        if (start > end) throw new ApiException(400, "INVALID_RANGE", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        if (end.DayNumber - start.DayNumber + 1 > MaxRevenueDays)
            throw new ApiException(400, "INVALID_RANGE", $"Chỉ xem được tối đa {MaxRevenueDays} ngày một lần.");

        var venues = await reports.GetVenuesAsync(ownerId, cancellationToken);
        if (venueId is long id && venues.All(v => v.Id != id)) throw VenueNotFound();

        var rows = await reports.GetPaymentsAsync(
            ownerId, venueId, BookingRules.SlotStart(start, 0), BookingRules.SlotStart(end, 0).AddDays(1), cancellationToken);
        var paid = rows.Where(r => r.Status == "paid").ToList();
        var refunds = rows.Where(r => r.Status != "paid").ToList();

        var totals = new OwnerRevenueTotalsDto(
            paid.Sum(r => r.Amount), paid.Sum(r => r.Commission), paid.Sum(r => r.OwnerAmount), paid.Count,
            paid.Where(r => r.PayoutStatus != "paid").Sum(r => r.OwnerAmount),
            paid.Where(r => r.PayoutStatus == "paid").Sum(r => r.OwnerAmount),
            refunds.Sum(r => r.Amount), refunds.Count);

        var byDay = paid.ToLookup(r => DateOnly.FromDateTime(VietnamTime.ToLocal(r.PaidAt).DateTime));
        var days = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1)
            .Select(i => start.AddDays(i))
            .Select(d => new OwnerRevenueDayDto(d, byDay[d].Sum(r => r.Amount), byDay[d].Sum(r => r.OwnerAmount), byDay[d].Count()))
            .ToList();
        var byVenue = paid.GroupBy(r => (r.VenueId, r.VenueName))
            .Select(g => new OwnerRevenueVenueDto(Id(g.Key.VenueId), g.Key.VenueName, g.Sum(r => r.Amount), g.Sum(r => r.OwnerAmount), g.Count()))
            .OrderByDescending(v => v.Net).ThenBy(v => v.VenueName, VenueCards.NameOrder)
            .ToList();
        var transactions = rows.OrderByDescending(r => r.PaidAt).Take(MaxTransactions)
            .Select(r => new OwnerRevenueTransactionDto(
                Id(r.PaymentId), Id(r.BookingId), r.VenueName, r.CourtName, r.Sport, r.PlayerName, r.StartAt, r.EndAt,
                r.Amount, r.Commission, r.OwnerAmount, r.Status, r.PayoutStatus, r.PaidAt))
            .ToList();

        return new OwnerRevenueResponse(
            venues.Select(Option).ToList(), venueId is long v ? Id(v) : null, start, end, totals, days, byVenue,
            transactions, rows.Count > MaxTransactions, now);
    }

    private static OwnerScheduleBookingDto ToSchedule(OwnerBookingRow b, DateOnly day)
    {
        var dayStart = BookingRules.SlotStart(day, 0);
        var start = b.StartAt < dayStart ? dayStart : b.StartAt;
        var end = b.EndAt > dayStart.AddDays(1) ? dayStart.AddDays(1) : b.EndAt;
        var startHour = (int)Math.Floor((start - dayStart).TotalHours);
        var hours = Math.Max(1, (int)Math.Ceiling((end - dayStart).TotalHours) - startHour);
        return new OwnerScheduleBookingDto(
            Id(b.Id), startHour, hours, b.StartAt, b.EndAt, b.Status, b.Price, b.PaymentStatus, b.PlayerName, b.PlayerPhone,
            b.Status == "pending" ? b.HoldExpiresAt : null);
    }

    private static OwnerVenueOptionDto Option(OwnerVenueRef v) => new(Id(v.Id), v.Name, v.Status);

    private static int SportRank(string sport)
    {
        var index = Array.IndexOf(SportOrder, sport);
        return index < 0 ? int.MaxValue : index;
    }

    private static ApiException VenueNotFound() => new(404, "VENUE_NOT_FOUND", "Không tìm thấy cụm sân của bạn.");
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
