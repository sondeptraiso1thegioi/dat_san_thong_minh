using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class AdminFinanceServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Refund_queue_is_oldest_first_and_always_reports_the_pending_total()
    {
        var repo = new FakeRepo();
        repo.AddRefund(1, "refund_pending", 150000, paidHoursAgo: 2);
        repo.AddRefund(2, "refund_pending", 240000, paidHoursAgo: 30);
        repo.AddRefund(3, "refunded", 120000, paidHoursAgo: 50);

        var pending = await Service(repo).ListRefundsAsync(null, default);
        Assert.Equal(new[] { "2", "1" }, pending.Items.Select(i => i.PaymentId));
        Assert.Equal((2, 390000L), (pending.PendingCount, pending.PendingAmount));

        var done = await Service(repo).ListRefundsAsync("refunded", default);
        Assert.Equal(new[] { "3" }, done.Items.Select(i => i.PaymentId));
        Assert.Equal(2, done.PendingCount);

        var error = await Assert.ThrowsAsync<ApiException>(() => Service(repo).ListRefundsAsync("paid", default));
        Assert.Equal("INVALID_STATUS", error.Code);
    }

    [Fact]
    public async Task Completing_a_refund_keeps_the_payout_state()
    {
        var repo = new FakeRepo();
        var payment = repo.AddPayment(5, "refund_pending", "none");
        var result = await Service(repo).CompleteRefundAsync(5, default);
        Assert.Equal(("5", "refunded"), (result.PaymentId, result.Status));
        Assert.Equal(("refunded", "none"), (payment.Status, payment.PayoutStatus));
        Assert.Equal(1, repo.Saves);
    }

    [Theory]
    [InlineData("refunded", 409, "ALREADY_REFUNDED")]
    [InlineData("paid", 409, "NOT_REFUND_PENDING")]
    public async Task Only_pending_refunds_can_be_completed(string status, int code, string error)
    {
        var repo = new FakeRepo();
        repo.AddPayment(5, status, status == "paid" ? "pending" : "none");
        var failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo).CompleteRefundAsync(5, default));
        Assert.Equal((code, error), (failure.StatusCode, failure.Code));
        Assert.Equal(0, repo.Saves);
        failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo).CompleteRefundAsync(99, default));
        Assert.Equal(404, failure.StatusCode);
    }

    [Fact]
    public async Task Payouts_group_by_owner_and_only_finished_games_are_eligible()
    {
        var repo = new FakeRepo();
        repo.AddPayout(1, owner: 2, ownerAmount: 248400, endHoursFromNow: -3);
        repo.AddPayout(2, owner: 2, ownerAmount: 138000, endHoursFromNow: 20);   // Chưa chơi.
        repo.AddPayout(3, owner: 3, ownerAmount: 92000, endHoursFromNow: -1);
        repo.AddPayout(4, owner: 2, ownerAmount: 110400, endHoursFromNow: -30);

        var result = await Service(repo).ListPayoutsAsync(default);
        Assert.Equal((358800L + 92000, 3), (result.EligibleAmount, result.EligibleCount));
        var first = result.Owners[0];
        Assert.Equal(("2", 358800L, 2, 138000L, 1), (first.OwnerId, first.EligibleAmount, first.EligibleCount, first.UpcomingAmount, first.UpcomingCount));
        Assert.Equal(new[] { "4", "1", "2" }, first.Items.Select(i => i.PaymentId)); // Đủ điều kiện trước, cũ nhất trước.
        Assert.Equal(new[] { true, true, false }, first.Items.Select(i => i.Eligible));
    }

    [Fact]
    public async Task Paying_an_owner_marks_exactly_the_selected_finished_payments()
    {
        var repo = new FakeRepo();
        repo.AddPayout(1, owner: 2, ownerAmount: 248400, endHoursFromNow: -3);
        repo.AddPayout(4, owner: 2, ownerAmount: 110400, endHoursFromNow: -30);
        repo.AddPayout(5, owner: 2, ownerAmount: 50000, endHoursFromNow: -2);
        var result = await Service(repo).PayOwnerAsync(2, Ids("1", "4"), default);

        Assert.Equal(("2", 2, 358800L), (result.OwnerId, result.Count, result.Amount));
        Assert.Equal(new[] { "paid", "paid", "pending" }, new long[] { 1, 4, 5 }.Select(id => repo.Payment(id).PayoutStatus));
        Assert.Equal(1, repo.Saves);
    }

    [Fact]
    public async Task Upcoming_games_cannot_be_paid_out()
    {
        var repo = new FakeRepo();
        repo.AddPayout(2, owner: 2, ownerAmount: 138000, endHoursFromNow: 20);
        var failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo).PayOwnerAsync(2, Ids("2"), default));
        Assert.Equal((409, "PAYOUT_NOT_ELIGIBLE"), (failure.StatusCode, failure.Code));
        Assert.Equal("pending", repo.Payment(2).PayoutStatus);
    }

    [Fact]
    public async Task Payments_of_another_owner_or_already_paid_are_refused()
    {
        var repo = new FakeRepo();
        repo.AddPayout(3, owner: 3, ownerAmount: 92000, endHoursFromNow: -1);
        var failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo).PayOwnerAsync(2, Ids("3"), default));
        Assert.Equal((409, "PAYOUT_CHANGED"), (failure.StatusCode, failure.Code));

        await Service(repo).PayOwnerAsync(3, Ids("3"), default);
        failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo).PayOwnerAsync(3, Ids("3"), default)); // Bấm 2 lần.
        Assert.Equal("PAYOUT_CHANGED", failure.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,-2")]
    public async Task Payout_request_needs_valid_ids(string ids)
    {
        var list = ids.Length == 0 ? [] : ids.Split(',');
        var failure = await Assert.ThrowsAsync<ApiException>(() => Service(new FakeRepo()).PayOwnerAsync(2, Ids(list), default));
        Assert.Equal((400, "INVALID_PAYMENTS"), (failure.StatusCode, failure.Code));
    }

    private static AdminPayoutRequest Ids(params string[] ids) => new() { PaymentIds = ids };

    private static AdminFinanceService Service(FakeRepo repo) => new(repo, new FixedClock(Now));

    private sealed class FakeRepo : IAdminFinanceRepository
    {
        private readonly List<RefundRow> refunds = [];
        private readonly Dictionary<long, Payment> payments = [];
        private readonly List<(PayoutRow Row, Payment Payment)> payouts = [];
        public int Saves { get; private set; }

        public Payment Payment(long id) => payments[id];

        public void AddRefund(long id, string status, long amount, int paidHoursAgo) =>
            refunds.Add(new RefundRow(id, id, amount, status, "An", "0900000004", "an@datsan.vn", "Cụm sân A", "Chủ sân A",
                "Tennis 1", "tennis", Now.AddDays(3), Now.AddDays(3).AddHours(1), "Người chơi hủy", Now.AddHours(-paidHoursAgo), $"SS{id}", $"BILL_{id}"));

        public Payment AddPayment(long id, string status, string payout) =>
            payments[id] = new Payment { Id = id, Type = "booking", BookingId = id, Amount = 150000, Status = status, PayoutStatus = payout };

        public void AddPayout(long id, long owner, long ownerAmount, int endHoursFromNow)
        {
            var payment = AddPayment(id, "paid", "pending");
            payment.OwnerAmount = ownerAmount;
            var end = Now.AddHours(endHoursFromNow);
            payouts.Add((new PayoutRow(id, id, owner, owner == 2 ? "Chủ sân A" : "Chủ sân B", $"owner{owner}@datsan.vn", null,
                "Cụm sân A", "Tennis 1", "tennis", "An", end.AddHours(-1), end, ownerAmount + 1000, 1000, ownerAmount, end.AddDays(-1)), payment));
        }

        public Task<IReadOnlyList<RefundRow>> ListRefundsAsync(string status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RefundRow>>(refunds.Where(r => r.Status == status).ToList());

        public Task<Payment?> GetBookingPaymentAsync(long paymentId, CancellationToken cancellationToken) =>
            Task.FromResult(payments.GetValueOrDefault(paymentId));

        public Task<IReadOnlyList<PayoutRow>> ListPendingPayoutsAsync(long? ownerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PayoutRow>>(payouts
                .Where(x => x.Payment.Status == "paid" && x.Payment.PayoutStatus == "pending" && (ownerId == null || x.Row.OwnerId == ownerId))
                .Select(x => x.Row).ToList());

        public Task<IReadOnlyList<Payment>> GetPaymentsAsync(IReadOnlyCollection<long> paymentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Payment>>(paymentIds.Where(payments.ContainsKey).Select(id => payments[id]).ToList());

        public Task SaveChangesAsync(CancellationToken cancellationToken) { Saves++; return Task.CompletedTask; }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
