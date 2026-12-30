using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Doanh thu nền tảng: hoa hồng + VIP theo ngày thanh toán giờ Việt Nam, khoản hoàn tiền không tính.</summary>
public sealed class AdminRevenueServiceTests
{
    // 2026-12-10 05:00 UTC = 12:00 ngày 10/12/2026 giờ Việt Nam.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private static FakeRepo Sample() => new()
    {
        Rows =
        [
            Row(1, "booking", "paid", 300000, 24000, new(2026, 12, 9, 10, 0, 0, Vn), venue: 1, "Sân 1"),
            Row(2, "booking", "paid", 150000, 12000, new(2026, 12, 9, 23, 30, 0, Vn), venue: 2, "Sân 2"),
            Row(3, "booking", "refund_pending", 200000, 16000, new(2026, 12, 8, 9, 0, 0, Vn), venue: 1, "Sân 1"),
            Row(4, "vip", "paid", 299000, 299000, new(2026, 12, 8, 17, 30, 0, TimeSpan.Zero), venue: 2, "VIP 30 ngày"), // = 00:30 ngày 9 giờ VN.
            Row(5, "vip", "paid", 99000, 99000, new(2026, 12, 1, 8, 0, 0, Vn), venue: 1, "VIP 7 ngày"),
        ],
    };

    [Fact]
    public async Task Totals_add_booking_commission_and_vip_sales_but_not_refunds()
    {
        var t = (await Service(Sample()).GetRevenueAsync(null, null, default)).Totals;
        Assert.Equal(36000L + 398000L, t.Total);
        Assert.Equal((36000L, 450000L, 2), (t.BookingCommission, t.BookingGross, t.BookingPayments));
        Assert.Equal((398000L, 2), (t.VipRevenue, t.VipPurchases));
        Assert.Equal((1, 16000L), (t.RefundCount, t.RefundedCommission));
    }

    [Fact]
    public async Task Days_use_the_vietnam_payment_date()
    {
        var result = await Service(Sample()).GetRevenueAsync(Today.AddDays(-6), Today, default);
        Assert.Equal(7, result.Days.Count);
        var day9 = result.Days.Single(d => d.Date == new DateOnly(2026, 12, 9));
        Assert.Equal((36000L, 299000L, 335000L), (day9.Commission, day9.Vip, day9.Total));
        Assert.Equal(0L, result.Days.Single(d => d.Date == new DateOnly(2026, 12, 8)).Total); // Khoản hoàn tiền không tính.
        Assert.Equal(335000L, result.Totals.Total); // Gói VIP ngày 1/12 nằm ngoài 7 ngày.
    }

    [Fact]
    public async Task Venues_and_plans_are_ranked_by_platform_money()
    {
        var result = await Service(Sample()).GetRevenueAsync(null, null, default);
        Assert.Equal(["2", "1"], result.Venues.Select(v => v.VenueId));
        Assert.Equal((12000L, 299000L, 311000L, 1), (result.Venues[0].Commission, result.Venues[0].Vip, result.Venues[0].Total, result.Venues[0].Bookings));
        Assert.Equal(["VIP 30 ngày", "VIP 7 ngày"], result.Plans.Select(p => p.PlanName));
    }

    [Fact]
    public async Task Transactions_are_newest_first_and_refunds_keep_nothing_for_the_platform()
    {
        var result = await Service(Sample()).GetRevenueAsync(null, null, default);
        Assert.Equal(["2", "1", "4", "3", "5"], result.Transactions.Select(t => t.PaymentId));
        Assert.Equal(0L, result.Transactions.Single(t => t.PaymentId == "3").PlatformAmount);
        Assert.Equal(299000L, result.Transactions.Single(t => t.PaymentId == "4").PlatformAmount);
        Assert.False(result.TransactionsTruncated);
    }

    [Fact]
    public async Task Range_is_validated()
    {
        var service = Service(Sample());
        Assert.Equal("INVALID_RANGE", (await Assert.ThrowsAsync<ApiException>(() => service.GetRevenueAsync(Today, Today.AddDays(-1), default))).Code);
        Assert.Equal("INVALID_RANGE", (await Assert.ThrowsAsync<ApiException>(() => service.GetRevenueAsync(Today.AddDays(-400), Today, default))).Code);
    }

    private static RevenuePaymentRow Row(long id, string type, string status, long amount, long commission, DateTimeOffset paidAt, long venue, string detail) =>
        new(id, type, status, amount, commission, paidAt, venue, venue == 1 ? "Cụm sân A" : "Cụm sân B", venue == 1 ? "Chủ sân A" : "Chủ sân B", detail);

    private static AdminRevenueService Service(FakeRepo repo) => new(repo, new FixedClock(Now));

    private sealed class FakeRepo : IAdminRevenueRepository
    {
        public List<RevenuePaymentRow> Rows { get; init; } = [];
        public Task<IReadOnlyList<RevenuePaymentRow>> GetPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RevenuePaymentRow>>(Rows.Where(r => r.PaidAt >= from && r.PaidAt < to).ToList());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
