using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Mua gói VIP: tạo hóa đơn, callback kích hoạt/nối tiếp, thất bại, quản lý gói và dọn dữ liệu — không cần DB.</summary>
public sealed class VipServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 3, 0, 0, TimeSpan.Zero);
    private const string Secret = "test-secret-key-0123456789";
    private const long Owner = 2, OtherOwner = 9;

    [Fact]
    public async Task Purchase_creates_pending_subscription_and_platform_only_payment()
    {
        var repo = Repo();
        var gateway = new FakeGateway();
        var result = await Service(repo, gateway).StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "2" }, default);

        var subscription = Assert.Single(repo.Subscriptions);
        Assert.Equal((3L, 2L, "pending", (DateTimeOffset?)null), (subscription.VenueId, subscription.PlanId, subscription.Status, subscription.StartAt));
        var payment = Assert.Single(repo.Payments);
        Assert.Equal(("vip", subscription.Id, 299000L, "pending", "none"), (payment.Type, payment.VipSubscriptionId!.Value, payment.Amount, payment.Status, payment.PayoutStatus));
        Assert.Null(payment.BookingId);
        Assert.StartsWith("VIP3-", payment.TxnRef);
        Assert.True(VipRules.IsVipOrder(payment.TxnRef));
        Assert.Equal("BILL_1", payment.TransactionNo);
        Assert.Equal((payment.TxnRef, 299000L), Assert.Single(gateway.Calls));
        Assert.Equal(("BILL_1", "VIP 30 ngày", 30, "Cụm sân A"), (result.BillId, result.PlanName, result.DurationDays, result.VenueName));
    }

    [Theory]
    [InlineData(OtherOwner, 3L, "2", 404, "VENUE_NOT_FOUND")]
    [InlineData(Owner, 4L, "2", 409, "VENUE_NOT_APPROVED")]
    [InlineData(Owner, 3L, "5", 409, "PLAN_INACTIVE")]
    [InlineData(Owner, 3L, "77", 404, "PLAN_NOT_FOUND")]
    [InlineData(Owner, 3L, "abc", 400, "INVALID_PLAN")]
    public async Task Purchase_is_refused_for_wrong_owner_unapproved_venue_or_bad_plan(long owner, long venue, string plan, int status, string code)
    {
        var repo = Repo();
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service(repo, new FakeGateway()).StartPurchaseAsync(owner, venue, new VipPurchaseRequest { PlanId = plan }, default));
        Assert.Equal((status, code), (error.StatusCode, error.Code));
        Assert.Empty(repo.Payments);
    }

    [Fact]
    public async Task Paid_callback_activates_the_plan_from_now()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "2" }, default);

        var outcome = await service.HandleCallbackAsync(Callback(repo.Payments[0], "00"), default);

        Assert.Equal("paid", outcome.Outcome);
        var s = repo.Subscriptions[0];
        Assert.Equal(("active", (DateTimeOffset?)Now, (DateTimeOffset?)Now.AddDays(30)), (s.Status, s.StartAt, s.EndAt));
        var p = repo.Payments[0];
        Assert.Equal(("paid", 299000L, 0L, "none", "00"), (p.Status, p.CommissionAmount, p.OwnerAmount, p.PayoutStatus, p.ResponseCode));
        Assert.Equal(Now, p.PaidAt);
        Assert.Null(p.CommissionRate);
        Assert.Equal(1, repo.Commits);
    }

    [Fact]
    public async Task Buying_again_while_vip_queues_the_new_plan_after_the_current_one()
    {
        var repo = Repo();
        repo.Subscriptions.Add(new VipSubscription { Id = 50, VenueId = 3, PlanId = 2, Status = "active", StartAt = Now.AddDays(-5), EndAt = Now.AddDays(25) });
        var service = Service(repo, new FakeGateway());
        await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "1" }, default);

        await service.HandleCallbackAsync(Callback(repo.Payments[0], "00"), default);

        var queued = repo.Subscriptions.Single(s => s.Id != 50);
        Assert.Equal((Now.AddDays(25), Now.AddDays(32)), (queued.StartAt!.Value, queued.EndAt!.Value));

        var overview = await service.GetOverviewAsync(Owner, 3, default);
        Assert.Equal((Now.AddDays(25), Now.AddDays(32)), (overview.ActiveUntil!.Value, overview.PaidUntil!.Value));
        Assert.True(overview.CanBuy);
        Assert.Equal(["1", "2"], overview.Plans.Select(p => p.Id));   // Gói 5 đã ngừng bán không hiện.
    }

    [Fact]
    public async Task Failed_callback_cancels_the_purchase_and_repeats_are_ignored()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "2" }, default);
        var payment = repo.Payments[0];

        Assert.Equal("failed", (await service.HandleCallbackAsync(Callback(payment, "24"), default)).Outcome);
        Assert.Equal(("failed", "cancelled"), (payment.Status, repo.Subscriptions[0].Status));
        Assert.Equal("duplicate", (await service.HandleCallbackAsync(Callback(payment, "00"), default)).Outcome);
        Assert.Equal("cancelled", repo.Subscriptions[0].Status);
    }

    [Fact]
    public async Task Money_arriving_after_the_purchase_was_auto_cancelled_still_activates_it()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "1" }, default);
        repo.Subscriptions[0].Status = "cancelled"; // Job nền đã hủy vì chờ quá 24 giờ.

        Assert.Equal("paid", (await service.HandleCallbackAsync(Callback(repo.Payments[0], "00"), default)).Outcome);
        Assert.Equal("active", repo.Subscriptions[0].Status);
    }

    [Fact]
    public async Task Callback_with_bad_signature_or_wrong_amount_is_rejected()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "2" }, default);
        var good = Callback(repo.Payments[0], "00");

        var forged = new PaymentCallbackRequest { OrderId = good.OrderId, Amount = good.Amount, BillId = good.BillId, ResponseCode = "00", Signature = "00" };
        Assert.Equal("INVALID_SIGNATURE", (await Assert.ThrowsAsync<ApiException>(() => service.HandleCallbackAsync(forged, default))).Code);

        var cheaper = Signed(good.OrderId!, 1000, good.BillId!, "00");
        Assert.Equal("AMOUNT_MISMATCH", (await Assert.ThrowsAsync<ApiException>(() => service.HandleCallbackAsync(cheaper, default))).Code);
        Assert.Equal("pending", repo.Payments[0].Status);
    }

    [Fact]
    public async Task Owner_only_sees_payment_status_of_own_venues()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        var checkout = await service.StartPurchaseAsync(Owner, 3, new VipPurchaseRequest { PlanId = "2" }, default);

        var status = await service.GetPaymentStatusAsync(Owner, long.Parse(checkout.PaymentId), default);
        Assert.Equal(("pending", "pending"), (status.Status, status.SubscriptionStatus));
        var error = await Assert.ThrowsAsync<ApiException>(() => service.GetPaymentStatusAsync(OtherOwner, long.Parse(checkout.PaymentId), default));
        Assert.Equal(404, error.StatusCode);
    }

    [Fact]
    public async Task Admin_creates_and_updates_plans_with_validation()
    {
        var repo = Repo();
        var service = Service(repo, new FakeGateway());
        var created = await service.CreatePlanAsync(new VipPlanInput { Name = "  VIP 90 ngày ", DurationDays = 90, Price = 699000 }, default);
        Assert.Equal(("VIP 90 ngày", 90, 699000L, true), (created.Name, created.DurationDays, created.Price, created.IsActive));

        var updated = await service.UpdatePlanAsync(1, new VipPlanInput { Name = "VIP 7 ngày", DurationDays = 7, Price = 89000, IsActive = false }, default);
        Assert.Equal((89000L, false), (updated.Price, updated.IsActive));
        Assert.Equal(4, (await service.ListPlansAsync(default)).Count); // Admin thấy cả gói ngừng bán.

        var badPrice = await Assert.ThrowsAsync<ApiException>(() => service.CreatePlanAsync(new VipPlanInput { Name = "Rẻ", DurationDays = 7, Price = 0 }, default));
        Assert.Equal("INVALID_PLAN_PRICE", badPrice.Code);
        var badDays = await Assert.ThrowsAsync<ApiException>(() => service.UpdatePlanAsync(2, new VipPlanInput { Name = "Dài", DurationDays = 400, Price = 9000 }, default));
        Assert.Equal("INVALID_PLAN_DURATION", badDays.Code);
        Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => service.UpdatePlanAsync(77, new VipPlanInput { Name = "X y", DurationDays = 7, Price = 9000 }, default))).StatusCode);
    }

    [Fact]
    public async Task Maintenance_expires_ended_plans_and_cancels_purchases_unpaid_for_a_day()
    {
        var repo = Repo();
        var result = await VipService.RunMaintenanceAsync(repo, Now, default);
        Assert.Equal((Now, Now.AddHours(-24)), (repo.ExpireNow!.Value, repo.CancelBefore!.Value));
        Assert.Equal((0, 0), result);
    }

    [Theory]
    [InlineData(null, 0, 30)]      // Chưa có VIP: bắt đầu ngay.
    [InlineData(-2, 0, 30)]        // Gói cũ đã hết: bắt đầu ngay.
    [InlineData(10, 10, 40)]       // Đang VIP tới 10 ngày nữa: nối tiếp.
    public void Period_starts_now_or_after_the_current_plan(int? endInDays, int startDays, int endDays)
    {
        var (start, end) = VipRules.Period(endInDays is int d ? Now.AddDays(d) : null, Now, 30);
        Assert.Equal((Now.AddDays(startDays), Now.AddDays(endDays)), (start, end));
    }

    [Theory]
    [InlineData("VIP1-20261209-abc", true)]
    [InlineData("SS7-20261209-abc", false)]
    [InlineData(null, false)]
    public void Vip_orders_are_recognised_by_prefix(string? orderId, bool expected) =>
        Assert.Equal(expected, VipRules.IsVipOrder(orderId));

    // ---------- trợ giúp ----------

    private static FakeRepo Repo() => new()
    {
        Venues = [new(3, Owner, "Cụm sân A", "approved"), new(4, Owner, "Cụm sân mới", "pending"), new(8, OtherOwner, "Cụm sân khác", "approved")],
        Plans =
        [
            new VipPlan { Id = 1, Name = "VIP 7 ngày", DurationDays = 7, Price = 99000, IsActive = true },
            new VipPlan { Id = 2, Name = "VIP 30 ngày", DurationDays = 30, Price = 299000, IsActive = true },
            new VipPlan { Id = 5, Name = "VIP cũ", DurationDays = 14, Price = 150000, IsActive = false },
        ],
    };

    private static VipService Service(FakeRepo repo, FakeGateway gateway) =>
        new(repo, gateway, Options.Create(new PaymentGatewayOptions { BaseUrl = "http://gateway.test", SecretKey = Secret }), new FixedClock(Now));

    private static PaymentCallbackRequest Callback(Payment payment, string code) =>
        Signed(payment.TxnRef, payment.Amount, payment.TransactionNo!, code);

    private static PaymentCallbackRequest Signed(string orderId, long amount, string billId, string code) => new()
    {
        OrderId = orderId, Amount = amount, BillId = billId, ResponseCode = code,
        Signature = PaymentSecurity.Sign(PaymentSecurity.CallbackData(orderId, amount, billId, code), Secret),
    };

    private sealed class FakeGateway : IPaymentGatewayClient
    {
        public List<(string OrderId, long Amount)> Calls { get; } = [];
        public Task<GatewayBill> CreateBillAsync(string orderId, long amount, string orderInfo, CancellationToken cancellationToken)
        {
            Calls.Add((orderId, amount));
            return Task.FromResult(new GatewayBill($"BILL_{Calls.Count}", $"https://qr.test/BILL_{Calls.Count}"));
        }
    }

    private sealed class FakeRepo : IVipRepository
    {
        public List<(long Id, long OwnerId, string Name, string Status)> Venues { get; init; } = [];
        public List<VipPlan> Plans { get; init; } = [];
        public List<VipSubscription> Subscriptions { get; } = [];
        public List<Payment> Payments { get; } = [];
        public int Commits { get; private set; }
        public DateTimeOffset? ExpireNow { get; private set; }
        public DateTimeOffset? CancelBefore { get; private set; }

        public Task<VipVenueInfo?> GetOwnedVenueAsync(long venueId, long ownerId, CancellationToken cancellationToken) =>
            Task.FromResult(Venues.Where(v => v.Id == venueId && v.OwnerId == ownerId)
                .Select(v => new VipVenueInfo(v.Id, v.Name, v.Status)).SingleOrDefault());

        public Task<IReadOnlyList<VipPlan>> GetPlansAsync(bool activeOnly, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VipPlan>>(Plans.Where(p => !activeOnly || p.IsActive).OrderBy(p => p.DurationDays).ThenBy(p => p.Price).ToList());

        public Task<VipPlan?> FindPlanAsync(long planId, CancellationToken cancellationToken) =>
            Task.FromResult(Plans.SingleOrDefault(p => p.Id == planId));

        public Task AddPlanAsync(VipPlan plan, CancellationToken cancellationToken)
        {
            plan.Id = Plans.Max(p => p.Id) + 1;
            Plans.Add(plan);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<VipPurchaseRow>> GetPurchasesAsync(long venueId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VipPurchaseRow>>(Subscriptions.Where(s => s.VenueId == venueId)
                .OrderByDescending(s => s.Id).Take(limit)
                .Select(s =>
                {
                    var plan = Plans.Single(p => p.Id == s.PlanId);
                    var payment = Payments.Where(p => p.VipSubscriptionId == s.Id).OrderByDescending(p => p.Id).FirstOrDefault();
                    return new VipPurchaseRow(s.Id, plan.Name, plan.DurationDays, s.Status, s.StartAt, s.EndAt, s.CreatedAt, payment?.Amount, payment?.Status);
                }).ToList());

        public Task<DateTimeOffset?> GetLatestActiveEndAsync(long venueId, CancellationToken cancellationToken) =>
            Task.FromResult(Subscriptions.Where(s => s.VenueId == venueId && s.Status == "active").Select(s => s.EndAt).Max());

        public Task<(VipSubscription Subscription, Payment Payment)> CreatePurchaseAsync(
            long venueId, VipPlan plan, string orderId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var subscription = new VipSubscription { Id = 100 + Subscriptions.Count, VenueId = venueId, PlanId = plan.Id, Status = "pending", CreatedAt = now };
            Subscriptions.Add(subscription);
            var payment = new Payment
            {
                Id = 500 + Payments.Count, Type = "vip", VipSubscriptionId = subscription.Id, Amount = plan.Price,
                Status = "pending", PayoutStatus = "none", TxnRef = orderId,
            };
            Payments.Add(payment);
            return Task.FromResult((subscription, payment));
        }

        public Task<VipPaymentRow?> GetPaymentAsync(long paymentId, CancellationToken cancellationToken)
        {
            var payment = Payments.SingleOrDefault(p => p.Id == paymentId && p.Type == "vip");
            if (payment is null) return Task.FromResult<VipPaymentRow?>(null);
            var s = Subscriptions.Single(x => x.Id == payment.VipSubscriptionId);
            var owner = Venues.Single(v => v.Id == s.VenueId).OwnerId;
            return Task.FromResult<VipPaymentRow?>(new VipPaymentRow(payment.Id, owner, payment.Status, s.Status, s.StartAt, s.EndAt));
        }

        public Task<IVipCallbackScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken)
        {
            var payment = Payments.SingleOrDefault(p => p.TxnRef == orderId && p.Type == "vip");
            if (payment is null) return Task.FromResult<IVipCallbackScope?>(null);
            var s = Subscriptions.Single(x => x.Id == payment.VipSubscriptionId);
            var duration = Plans.Single(p => p.Id == s.PlanId).DurationDays;
            var latest = Subscriptions.Where(x => x.VenueId == s.VenueId && x.Id != s.Id && x.Status == "active").Select(x => x.EndAt).Max();
            return Task.FromResult<IVipCallbackScope?>(new Scope(this, payment, s, duration, latest));
        }

        public Task<int> ExpireEndedAsync(DateTimeOffset now, CancellationToken cancellationToken) { ExpireNow = now; return Task.FromResult(0); }
        public Task<int> CancelStalePendingAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) { CancelBefore = createdBefore; return Task.FromResult(0); }
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        private sealed class Scope(FakeRepo repo, Payment payment, VipSubscription subscription, int days, DateTimeOffset? latest) : IVipCallbackScope
        {
            public Payment Payment { get; } = payment;
            public VipSubscription Subscription { get; } = subscription;
            public int DurationDays { get; } = days;
            public DateTimeOffset? LatestActiveEnd { get; } = latest;
            public Task CommitAsync(CancellationToken cancellationToken) { repo.Commits++; return Task.CompletedTask; }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
