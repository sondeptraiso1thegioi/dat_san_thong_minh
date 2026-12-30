using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class OwnerReportServiceTests
{
    // 2026-11-29 05:00 UTC = 12:00 Chủ nhật 29/11/2026 giờ Việt Nam.
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    [Fact]
    public async Task Schedule_defaults_to_the_first_approved_venue_and_today()
    {
        var result = await Service(new FakeRepo()).GetScheduleAsync(2, null, null, default);
        Assert.Equal(("1", Today), (result.VenueId, result.Date));
        Assert.Equal(new[] { "3", "1" }, result.Venues.Select(v => v.Id)); // Mới nhất trước, gồm cả sân chờ duyệt.
    }

    [Fact]
    public async Task Schedule_places_bookings_on_their_courts_and_hides_expired_holds()
    {
        var repo = new FakeRepo
        {
            Bookings =
            [
                Row(1, court: 1, 18, 2, "confirmed", "paid"),
                Row(2, court: 11, 9, 1, "pending", null, holdMinutes: 5),
                Row(3, court: 2, 10, 1, "pending", null, holdMinutes: -1),   // Giữ chỗ đã hết hạn.
                Row(4, court: 12, 7, 1, "confirmed", "paid"),                // Sân con đã ngừng nhưng còn booking.
            ],
        };
        var result = await Service(repo).GetScheduleAsync(2, 1, Today, default);

        Assert.Equal(new[] { "1", "2", "12", "11" }, result.Courts.Select(c => c.Id)); // Tennis trước cầu lông; sân 13 ngừng, không booking → ẩn.
        Assert.Equal(Enumerable.Range(6, 16), result.Hours);                     // Mở 06:00–22:00.
        var tennis = Assert.Single(result.Courts[0].Bookings);
        Assert.Equal((18, 2, "confirmed", "paid", "An", "0900000004"), (tennis.StartHour, tennis.Hours, tennis.Status, tennis.PaymentStatus, tennis.PlayerName, tennis.PlayerPhone));
        Assert.Empty(result.Courts[1].Bookings);
        Assert.False(result.Courts[2].IsActive);
        var hold = Assert.Single(result.Courts[3].Bookings);
        Assert.Equal(("pending", Now.AddMinutes(5)), (hold.Status, hold.HoldExpiresAt));
        Assert.Equal((3, 4, 16 * 3, 240000L + 120000, 1),
            (result.Summary.Bookings, result.Summary.BookedHours, result.Summary.OpenHours, result.Summary.ConfirmedAmount, result.Summary.PendingHolds));
    }

    [Fact]
    public async Task Hours_outside_the_current_opening_time_still_show_their_bookings()
    {
        var repo = new FakeRepo { Bookings = [Row(1, court: 1, 22, 1, "confirmed", "paid")] }; // Đóng cửa 22:00 (đã đổi sau khi đặt).
        var result = await Service(repo).GetScheduleAsync(2, 1, Today, default);
        Assert.Equal(22, result.Hours[^1]);
    }

    [Fact]
    public async Task Other_owners_venues_are_not_found()
    {
        var error = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeRepo()).GetScheduleAsync(2, 99, null, default));
        Assert.Equal((404, "VENUE_NOT_FOUND"), (error.StatusCode, error.Code));
        error = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeRepo()).GetRevenueAsync(2, null, null, 99, default));
        Assert.Equal(404, error.StatusCode);
        error = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeRepo()).GetUpcomingAsync(2, 99, null, default));
        Assert.Equal(404, error.StatusCode);
    }

    [Fact]
    public async Task Owner_without_venues_gets_an_empty_schedule()
    {
        var result = await Service(new FakeRepo()).GetScheduleAsync(7, null, null, default);
        Assert.Null(result.VenueId);
        Assert.Empty(result.Courts);
    }

    [Theory]
    [InlineData(-366)]
    [InlineData(31)]
    public async Task Schedule_rejects_dates_outside_the_window(int offset)
    {
        var error = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeRepo()).GetScheduleAsync(2, 1, Today.AddDays(offset), default));
        Assert.Equal("INVALID_DATE", error.Code);
    }

    [Fact]
    public async Task Upcoming_skips_finished_and_expired_bookings()
    {
        var repo = new FakeRepo
        {
            Bookings =
            [
                Row(1, court: 1, 9, 1, "confirmed", "paid"),                   // 09:00–10:00 hôm nay: đã xong.
                Row(2, court: 1, 11, 2, "confirmed", "paid"),                  // Đang diễn ra.
                Row(3, court: 2, 18, 1, "pending", null, holdMinutes: 4),
                Row(4, court: 2, 19, 1, "pending", null, holdMinutes: -2),
                Row(5, court: 1, 8, 1, "confirmed", "paid", dayOffset: 2),
            ],
        };
        var result = await Service(repo).GetUpcomingAsync(2, null, null, default);
        Assert.Equal(new[] { "2", "3", "5" }, result.Select(b => b.Id));
        Assert.Equal(new[] { "2" }, (await Service(repo).GetUpcomingAsync(2, null, 1, default)).Select(b => b.Id));
        var error = await Assert.ThrowsAsync<ApiException>(() => Service(repo).GetUpcomingAsync(2, null, 0, default));
        Assert.Equal("INVALID_LIMIT", error.Code);
    }

    [Fact]
    public async Task Revenue_counts_only_paid_money_and_keeps_refunds_apart()
    {
        var repo = new FakeRepo
        {
            Payments =
            [
                Pay(1, venue: 1, 270000, "paid", "pending", PaidAt(28, 9)),
                Pay(2, venue: 3, 100000, "paid", "paid", PaidAt(29, 8)),
                Pay(3, venue: 1, 150000, "refund_pending", "none", PaidAt(27, 10)),
                Pay(4, venue: 1, 120000, "refunded", "none", PaidAt(20, 10)),
            ],
        };
        var result = await Service(repo).GetRevenueAsync(2, null, null, null, default);

        Assert.Equal((Today.AddDays(-29), Today, 30), (result.From, result.To, result.Days.Count));
        var t = result.Totals;
        Assert.Equal((370000L, 29600L, 340400L, 2), (t.Gross, t.Commission, t.Net, t.Bookings)); // 8% của từng khoản.
        Assert.Equal((248400L, 92000L), (t.PayoutPending, t.PayoutPaid));
        Assert.Equal((270000L, 2), (t.Refunds, t.RefundCount));
        Assert.Equal((270000L, 248400L, 1), Day(result, 28));
        Assert.Equal((100000L, 92000L, 1), Day(result, 29));
        Assert.Equal((0L, 0L, 0), Day(result, 27)); // Khoản chờ hoàn không vào doanh thu.
        Assert.Equal(new[] { "1", "3" }, result.ByVenue.Select(v => v.VenueId));
        Assert.Equal(4, result.Transactions.Count);
        Assert.Equal("2", result.Transactions[0].PaymentId); // Mới nhất trước.
        Assert.False(result.TransactionsTruncated);
    }

    [Fact]
    public async Task Revenue_uses_the_vietnam_date_of_payment()
    {
        // 17:30 UTC ngày 27 = 00:30 ngày 28 giờ Việt Nam.
        var repo = new FakeRepo { Payments = [Pay(1, venue: 1, 100000, "paid", "pending", new DateTimeOffset(2026, 11, 27, 17, 30, 0, TimeSpan.Zero))] };
        var result = await Service(repo).GetRevenueAsync(2, Today.AddDays(-6), Today, null, default);
        Assert.Equal(1, Day(result, 28).Item3);
        Assert.Equal(0, Day(result, 27).Item3);
    }

    [Theory]
    [InlineData(5, 1)]      // Bắt đầu sau kết thúc.
    [InlineData(-400, 0)]   // Hơn 366 ngày.
    public async Task Revenue_rejects_bad_ranges(int fromOffset, int toOffset)
    {
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service(new FakeRepo()).GetRevenueAsync(2, Today.AddDays(fromOffset), Today.AddDays(toOffset), null, default));
        Assert.Equal((400, "INVALID_RANGE"), (error.StatusCode, error.Code));
    }

    [Fact]
    public async Task Long_transaction_lists_are_capped()
    {
        var repo = new FakeRepo
        {
            Payments = Enumerable.Range(1, OwnerReportService.MaxTransactions + 1)
                .Select(i => Pay(i, venue: 1, 1000, "paid", "pending", Now.AddMinutes(-i))).ToList(),
        };
        var result = await Service(repo).GetRevenueAsync(2, null, null, null, default);
        Assert.Equal(OwnerReportService.MaxTransactions, result.Transactions.Count);
        Assert.True(result.TransactionsTruncated);
        Assert.Equal(OwnerReportService.MaxTransactions + 1, result.Totals.Bookings); // Tổng vẫn tính đủ.
    }

    private static (long, long, int) Day(DatSan.Api.DTOs.OwnerRevenueResponse result, int day)
    {
        var d = result.Days.Single(x => x.Date == new DateOnly(2026, 11, day));
        return (d.Gross, d.Net, d.Bookings);
    }

    private static DateTimeOffset PaidAt(int day, int hour) => new(2026, 11, day, hour, 0, 0, Vn);

    private static OwnerBookingRow Row(long id, long court, int startHour, int hours, string status, string? payment,
        int holdMinutes = 0, int dayOffset = 0)
    {
        var start = BookingRules.SlotStart(Today.AddDays(dayOffset), startHour);
        var price = 120000L * hours;
        var sport = court >= 11 ? "badminton" : "tennis";
        return new OwnerBookingRow(id, 1, "Cụm sân A", court, $"Sân {court}", sport, start, start.AddHours(hours), status, price,
            status == "pending" ? Now.AddMinutes(holdMinutes) : null, "An", "0900000004", payment);
    }

    private static OwnerPaymentRow Pay(long id, long venue, long amount, string status, string payout, DateTimeOffset paidAt)
    {
        var (commission, owner) = PaymentRules.Split(amount, 0.08m);
        var start = paidAt.AddDays(1);
        return new OwnerPaymentRow(id, id, venue, venue == 1 ? "Cụm sân A" : "Cụm sân C", "Tennis 1", "tennis", "An",
            start, start.AddHours(1), amount, commission, owner, status, payout, paidAt);
    }

    private static OwnerReportService Service(FakeRepo repo) => new(repo, new FixedClock(Now));

    private sealed class FakeRepo : IOwnerReportRepository
    {
        private static readonly OwnerVenueRef[] Venues =
        [
            new(3, "Cụm sân C", "pending", new TimeOnly(6, 0), new TimeOnly(22, 0)),
            new(1, "Cụm sân A", "approved", new TimeOnly(6, 0), new TimeOnly(22, 0)),
        ];
        public List<OwnerBookingRow> Bookings { get; init; } = [];
        public List<OwnerPaymentRow> Payments { get; init; } = [];

        public Task<IReadOnlyList<OwnerVenueRef>> GetVenuesAsync(long ownerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OwnerVenueRef>>(ownerId == 2 ? Venues : []);

        public Task<IReadOnlyList<OwnerCourtRef>> GetCourtsAsync(long venueId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OwnerCourtRef>>(
            [
                new(11, "Cầu lông A", "badminton", "indoor", true),
                new(2, "Sân 2", "tennis", "outdoor", true),
                new(1, "Sân 1", "tennis", "outdoor", true),
                new(12, "Sân cũ 12", "tennis", "outdoor", false),
                new(13, "Sân cũ 13", "tennis", "outdoor", false),
            ]);

        public Task<IReadOnlyList<OwnerBookingRow>> GetBookingsAsync(long ownerId, long? venueId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OwnerBookingRow>>(Bookings.Where(b => b.StartAt < to && from < b.EndAt).ToList());

        public Task<IReadOnlyList<OwnerPaymentRow>> GetPaymentsAsync(long ownerId, long? venueId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OwnerPaymentRow>>(Payments.Where(p => p.PaidAt >= from && p.PaidAt < to && (venueId == null || p.VenueId == venueId)).ToList());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
