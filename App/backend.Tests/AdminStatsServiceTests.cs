using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class AdminStatsServiceTests
{
    // 2026-11-29 05:00 UTC = 12:00 ngày 29/11/2026 giờ Việt Nam.
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private static FakeRepo Sample() => new()
    {
        Bookings =
        [
            Booking(1, venue: 1, "tennis", day: 28, hour: 18, hours: 2, "confirmed", 300000),
            Booking(2, venue: 1, "tennis", day: 28, hour: 19, hours: 1, "completed", 150000),
            Booking(3, venue: 2, "badminton", day: 27, hour: 23, hours: 1, "confirmed", 100000),
            Booking(4, venue: 2, "badminton", day: 26, hour: 7, hours: 1, "cancelled", 100000), // Hủy sau khi trả tiền.
        ],
        Payments =
        [
            new(300000, 24000, new DateTimeOffset(2026, 11, 27, 10, 0, 0, Vn)),
            new(150000, 12000, new DateTimeOffset(2026, 11, 28, 9, 0, 0, Vn)),
            new(100000, 8000, new DateTimeOffset(2026, 11, 27, 17, 30, 0, TimeSpan.Zero)), // = 00:30 ngày 28 giờ VN.
        ],
        Users = [new("player", Now.AddDays(-1)), new("player", Now.AddDays(-3)), new("owner", Now.AddDays(-2))],
    };

    [Fact]
    public async Task Totals_count_paid_bookings_by_play_time_and_money_by_payment_time()
    {
        var result = await Service(Sample()).GetTrafficAsync(null, null, default);

        Assert.Equal((Today.AddDays(-29), Today, 30), (result.From, result.To, result.Days.Count));
        var t = result.Totals;
        Assert.Equal((3, 4), (t.Bookings, t.BookedHours));                 // Booking đã hủy không tính vào lưu lượng.
        Assert.Equal((550000L, 44000L, 3), (t.Gross, t.Commission, t.Payments));
        Assert.Equal(1, t.CancelledAfterPayment);
        Assert.Equal((2, 1), (t.NewPlayers, t.NewOwners));
    }

    [Fact]
    public async Task Vip_sales_are_reported_apart_from_booking_money()
    {
        var repo = new FakeRepo
        {
            VipPayments = [new(299000, 299000, Now.AddDays(-1)), new(99000, 99000, Now.AddDays(-2)), new(99000, 99000, Now.AddDays(-45))],
        };
        var t = (await Service(repo).GetTrafficAsync(null, null, default)).Totals;
        Assert.Equal((398000L, 2), (t.VipRevenue, t.VipPurchases)); // Lượt mua 45 ngày trước nằm ngoài 30 ngày.
        Assert.Equal((0L, 0L), (t.Gross, t.Commission));
    }

    [Fact]
    public async Task Days_use_the_vietnam_date()
    {
        var result = await Service(Sample()).GetTrafficAsync(Today.AddDays(-6), Today, default);
        var day28 = result.Days.Single(d => d.Date == new DateOnly(2026, 11, 28));
        Assert.Equal((2, 3, 250000L, 20000L), (day28.Bookings, day28.BookedHours, day28.Gross, day28.Commission));
        var day27 = result.Days.Single(d => d.Date == new DateOnly(2026, 11, 27));
        Assert.Equal((1, 300000L), (day27.Bookings, day27.Gross));
    }

    [Fact]
    public async Task Hour_buckets_count_every_court_hour_a_booking_occupies()
    {
        var result = await Service(Sample()).GetTrafficAsync(null, null, default);
        Assert.Equal(24, result.Hours.Count);
        var byHour = result.Hours.ToDictionary(h => h.Hour, h => h.BookedHours);
        Assert.Equal((1, 2, 1, 0), (byHour[18], byHour[19], byHour[23], byHour[7])); // 18–20h tính cho 18h và 19h.
    }

    [Fact]
    public async Task Venues_and_sports_are_ranked_by_bookings()
    {
        var result = await Service(Sample()).GetTrafficAsync(null, null, default);
        Assert.Equal(new[] { "1", "2" }, result.Venues.Select(v => v.VenueId));
        Assert.Equal((2, 3, 450000L, "Chủ sân A"), (result.Venues[0].Bookings, result.Venues[0].BookedHours, result.Venues[0].Amount, result.Venues[0].OwnerName));
        Assert.Equal(new[] { ("tennis", 2), ("badminton", 1) }, result.Sports.Select(s => (s.Sport, s.Bookings)));
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(-400, 0)]
    public async Task Bad_ranges_are_rejected(int fromOffset, int toOffset)
    {
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service(new FakeRepo()).GetTrafficAsync(Today.AddDays(fromOffset), Today.AddDays(toOffset), default));
        Assert.Equal((400, "INVALID_RANGE"), (error.StatusCode, error.Code));
    }

    [Fact]
    public async Task Empty_period_returns_zeroes_not_errors()
    {
        var result = await Service(new FakeRepo()).GetTrafficAsync(Today.AddDays(-6), Today, default);
        Assert.Equal(7, result.Days.Count);
        Assert.All(result.Hours, h => Assert.Equal(0, h.BookedHours));
        Assert.Empty(result.Venues);
        Assert.Equal(0, result.Totals.Bookings);
    }

    private static StatsBookingRow Booking(long id, long venue, string sport, int day, int hour, int hours, string status, long price)
    {
        var start = new DateTimeOffset(2026, 11, day, hour, 0, 0, Vn);
        return new StatsBookingRow(id, venue, venue == 1 ? "Cụm sân A" : "Cụm sân B", venue == 1 ? "Chủ sân A" : "Chủ sân B",
            sport, start, start.AddHours(hours), status, price);
    }

    private static AdminStatsService Service(FakeRepo repo) => new(repo, new FixedClock(Now));

    private sealed class FakeRepo : IAdminStatsRepository
    {
        public List<StatsBookingRow> Bookings { get; init; } = [];
        public List<StatsPaymentRow> Payments { get; init; } = [];
        public List<StatsUserRow> Users { get; init; } = [];

        public Task<IReadOnlyList<StatsBookingRow>> GetBookingsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatsBookingRow>>(Bookings.Where(b => b.StartAt >= from && b.StartAt < to).ToList());
        public Task<IReadOnlyList<StatsPaymentRow>> GetPaidPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatsPaymentRow>>(Payments.Where(p => p.PaidAt >= from && p.PaidAt < to).ToList());
        public List<StatsPaymentRow> VipPayments { get; init; } = [];
        public Task<IReadOnlyList<StatsPaymentRow>> GetPaidVipPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatsPaymentRow>>(VipPayments.Where(p => p.PaidAt >= from && p.PaidAt < to).ToList());
        public Task<IReadOnlyList<StatsUserRow>> GetNewUsersAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatsUserRow>>(Users.Where(u => u.CreatedAt >= from && u.CreatedAt < to).ToList());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
