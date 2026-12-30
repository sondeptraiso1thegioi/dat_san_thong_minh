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

public sealed class PaymentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 3, 0, 0, TimeSpan.Zero);
    private const string Secret = "test-secret-key-0123456789";

    [Fact]
    public async Task Checkout_creates_a_pending_payment_and_returns_the_gateway_qr()
    {
        var repo = new FakeRepo(Hold());
        var gateway = new FakeGateway();
        var result = await Service(repo, gateway, commissionRate: "0.1").StartCheckoutAsync(4, 7, default);

        var payment = Assert.Single(repo.Payments);
        Assert.Equal(("booking", 7L, 270000L, "pending", "none"), (payment.Type, payment.BookingId, payment.Amount, payment.Status, payment.PayoutStatus));
        Assert.Equal(0.1m, payment.CommissionRate);
        Assert.StartsWith("SS7-", payment.TxnRef);
        Assert.Equal("BILL_1", payment.TransactionNo);
        Assert.Equal(1, repo.Commits);
        Assert.Equal((payment.TxnRef, 270000L), Assert.Single(gateway.Calls));
        Assert.Equal(("BILL_1", "https://qr.test/BILL_1", 270000L, "pending"), (result.BillId, result.QrUrl, result.Amount, result.Status));
        Assert.Equal(Now.AddMinutes(8), result.ExpiresAt);
        Assert.Equal(payment.TxnRef, result.OrderId);
    }

    [Fact]
    public async Task Pressing_pay_again_reuses_the_open_payment()
    {
        var repo = new FakeRepo(Hold());
        var gateway = new FakeGateway();
        var first = await Service(repo, gateway).StartCheckoutAsync(4, 7, default);
        var second = await Service(repo, gateway).StartCheckoutAsync(4, 7, default);

        Assert.Single(repo.Payments);
        Assert.Equal(first.OrderId, second.OrderId);
        Assert.Equal(2, gateway.Calls.Count);
    }

    [Theory]
    [InlineData("confirmed", 8, 409, "ALREADY_PAID")]
    [InlineData("cancelled", 8, 409, "BOOKING_NOT_PAYABLE")]
    [InlineData("pending", -1, 409, "HOLD_EXPIRED")]
    public async Task Only_live_holds_can_be_paid(string status, int minutesLeft, int code, string error)
    {
        var repo = new FakeRepo(Hold(status, minutesLeft));
        var failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo, new FakeGateway()).StartCheckoutAsync(4, 7, default));
        Assert.Equal((code, error), (failure.StatusCode, failure.Code));
        Assert.Empty(repo.Payments);
        Assert.Equal(0, repo.Commits);
    }

    [Fact]
    public async Task Bookings_of_other_players_are_not_found()
    {
        var failure = await Assert.ThrowsAsync<ApiException>(() =>
            Service(new FakeRepo(Hold()), new FakeGateway()).StartCheckoutAsync(5, 7, default));
        Assert.Equal((404, "BOOKING_NOT_FOUND"), (failure.StatusCode, failure.Code));
    }

    [Fact]
    public async Task Gateway_down_is_a_502_and_the_payment_can_be_retried()
    {
        var repo = new FakeRepo(Hold());
        var failure = await Assert.ThrowsAsync<ApiException>(() =>
            Service(repo, new FakeGateway { Down = true }).StartCheckoutAsync(4, 7, default));
        Assert.Equal((502, "PAYMENT_GATEWAY_UNAVAILABLE"), (failure.StatusCode, failure.Code));
        var payment = Assert.Single(repo.Payments);
        Assert.Equal("pending", payment.Status);

        await Service(repo, new FakeGateway()).StartCheckoutAsync(4, 7, default);
        Assert.Single(repo.Payments);
    }

    [Fact]
    public async Task Missing_secret_key_is_reported_clearly()
    {
        var failure = await Assert.ThrowsAsync<ApiException>(() =>
            Service(new FakeRepo(Hold()), new FakeGateway(), secret: "").StartCheckoutAsync(4, 7, default));
        Assert.Equal((503, "PAYMENT_NOT_CONFIGURED"), (failure.StatusCode, failure.Code));
    }

    [Fact]
    public async Task Successful_callback_confirms_the_booking_and_splits_the_commission()
    {
        var repo = new FakeRepo(Hold());
        var payment = repo.Seed(Pending());
        var result = await Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment), default);

        Assert.Equal("paid", result.Outcome);
        Assert.Equal(("paid", "pending", "00"), (payment.Status, payment.PayoutStatus, payment.ResponseCode));
        Assert.Equal((21600L, 248400L), (payment.CommissionAmount, payment.OwnerAmount)); // 8% của 270.000.
        Assert.Equal(payment.Amount, payment.CommissionAmount + payment.OwnerAmount);       // Ràng buộc ck_payments_received.
        Assert.Equal(Now, payment.PaidAt);
        Assert.Equal("confirmed", repo.Booking.Status);
        Assert.Equal(1, repo.Commits);
    }

    [Fact]
    public async Task Repeated_callbacks_change_nothing()
    {
        var repo = new FakeRepo(Hold());
        var payment = repo.Seed(Pending());
        await Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment), default);
        var again = await Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment), default);
        Assert.Equal("duplicate", again.Outcome);
        Assert.Equal(1, repo.Commits);
    }

    [Fact]
    public async Task Failed_payment_keeps_the_hold_so_the_player_can_retry()
    {
        var repo = new FakeRepo(Hold());
        var payment = repo.Seed(Pending());
        var result = await Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment, responseCode: "24"), default);
        Assert.Equal("failed", result.Outcome);
        Assert.Equal(("failed", "24"), (payment.Status, payment.ResponseCode));
        Assert.Equal("pending", repo.Booking.Status);

        await Service(repo, new FakeGateway()).StartCheckoutAsync(4, 7, default); // Thử lại: hóa đơn mới.
        Assert.Equal(2, repo.Payments.Count);
        Assert.NotEqual(payment.TxnRef, repo.Payments[1].TxnRef);
    }

    [Theory]
    [InlineData("pending", -1)]   // Tiền về sau khi hết hạn giữ chỗ.
    [InlineData("cancelled", 8)]  // Người chơi đã hủy giữ chỗ.
    public async Task Late_money_does_not_confirm_the_booking(string status, int minutesLeft)
    {
        var repo = new FakeRepo(Hold(status, minutesLeft));
        var payment = repo.Seed(Pending());
        var result = await Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment), default);
        Assert.Equal("expired", result.Outcome);
        Assert.Equal(("failed", "EXPIRED"), (payment.Status, payment.ResponseCode));
        Assert.Equal(status, repo.Booking.Status);
    }

    [Fact]
    public async Task Forged_or_tampered_callbacks_are_rejected()
    {
        var repo = new FakeRepo(Hold());
        var payment = repo.Seed(Pending());
        var forged = Callback(payment, key: "another-secret-key-xyz");
        var tampered = new PaymentCallbackRequest
        {
            OrderId = payment.TxnRef, Amount = 1000, BillId = "BILL_1", ResponseCode = "00", Signature = Callback(payment).Signature,
        };
        foreach (var request in new[] { forged, tampered })
        {
            var failure = await Assert.ThrowsAsync<ApiException>(() => Service(repo, new FakeGateway()).HandleCallbackAsync(request, default));
            Assert.Equal((400, "INVALID_SIGNATURE"), (failure.StatusCode, failure.Code));
        }
        Assert.Equal("pending", payment.Status);
    }

    [Fact]
    public async Task Signed_but_wrong_amount_is_rejected()
    {
        var repo = new FakeRepo(Hold());
        var payment = repo.Seed(Pending());
        var failure = await Assert.ThrowsAsync<ApiException>(() =>
            Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(payment, amount: 1000), default));
        Assert.Equal((400, "AMOUNT_MISMATCH"), (failure.StatusCode, failure.Code));
    }

    [Fact]
    public async Task Unknown_order_is_not_found()
    {
        var repo = new FakeRepo(Hold());
        var stranger = new Payment { TxnRef = "SS99-x", Amount = 270000 };
        var failure = await Assert.ThrowsAsync<ApiException>(() =>
            Service(repo, new FakeGateway()).HandleCallbackAsync(Callback(stranger), default));
        Assert.Equal((404, "PAYMENT_NOT_FOUND"), (failure.StatusCode, failure.Code));
    }

    [Theory]
    [InlineData(270000, "0.08", 21600)]
    [InlineData(19, "0.5", 10)]      // 9,5 làm tròn lên như ROUND trong SQL.
    [InlineData(150000, "0", 0)]
    public void Commission_is_rounded_half_away_from_zero(long amount, string rate, long commission)
    {
        var (c, owner) = PaymentRules.Split(amount, decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal((commission, amount - commission), (c, owner));
    }

    [Theory]
    [InlineData("0.08", "0.08")]
    [InlineData("\"0.1\"", "0.1")]
    [InlineData("1.5", "0.08")]
    [InlineData("-0.1", "0.08")]
    [InlineData("abc", "0.08")]
    [InlineData(null, "0.08")]
    public void Commission_rate_falls_back_to_eight_percent(string? value, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), PaymentRules.ParseCommissionRate(value));

    [Fact]
    public void Hmac_matches_the_standard_test_vector_and_verification_is_strict()
    {
        const string vector = "f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8";
        Assert.Equal(vector, PaymentSecurity.Sign("The quick brown fox jumps over the lazy dog", "key"));
        Assert.True(PaymentSecurity.Verify("The quick brown fox jumps over the lazy dog", vector.ToUpperInvariant(), "key"));
        Assert.False(PaymentSecurity.Verify("The quick brown fox jumps over the lazy cat", vector, "key"));
        Assert.False(PaymentSecurity.Verify("x", null, "key"));
        Assert.Equal("orderId=SS1-a&amount=120000&billId=BILL_9&responseCode=00", PaymentSecurity.CallbackData("SS1-a", 120000, "BILL_9", "00"));
    }

    private static Booking Hold(string status = "pending", int minutesLeft = 8) => new()
    {
        Id = 7, UserId = 4, CourtId = 1, Status = status, Price = 270000, Source = "manual",
        StartAt = Now.AddDays(1), EndAt = Now.AddDays(1).AddHours(2), HoldExpiresAt = Now.AddMinutes(minutesLeft),
    };

    private static Payment Pending() => new()
    {
        Id = 50, Type = "booking", BookingId = 7, Amount = 270000, CommissionRate = 0.08m, Status = "pending",
        PayoutStatus = "none", TxnRef = "SS7-20261128025500-abcdef", TransactionNo = "BILL_1",
    };

    private static PaymentCallbackRequest Callback(Payment payment, string responseCode = "00", long? amount = null, string key = Secret)
    {
        var value = amount ?? payment.Amount;
        return new PaymentCallbackRequest
        {
            OrderId = payment.TxnRef, Amount = value, BillId = "BILL_1", ResponseCode = responseCode,
            Signature = PaymentSecurity.Sign(PaymentSecurity.CallbackData(payment.TxnRef, value, "BILL_1", responseCode), key),
        };
    }

    private static PaymentService Service(FakeRepo repo, FakeGateway gateway, string? commissionRate = null, string secret = Secret) =>
        new(repo, gateway, new FakeSettings(commissionRate),
            Options.Create(new PaymentGatewayOptions { BaseUrl = "http://gateway.test/api/MockGateway", SecretKey = secret }),
            new FixedClock(Now));

    private sealed class FakeRepo(Booking booking) : IPaymentRepository
    {
        public Booking Booking { get; } = booking;
        public List<Payment> Payments { get; } = [];
        public int Commits { get; set; }
        private long nextId = 50;

        public Payment Seed(Payment payment)
        {
            Payments.Add(payment);
            return payment;
        }

        public Task<IPaymentScope?> LockForCheckoutAsync(long bookingId, long userId, CancellationToken cancellationToken) =>
            Task.FromResult<IPaymentScope?>(bookingId == Booking.Id && userId == Booking.UserId
                ? new Scope(this, Payments.LastOrDefault(p => p.Status == "pending")) : null);

        public Task<IPaymentScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken) =>
            Task.FromResult<IPaymentScope?>(Payments.FirstOrDefault(p => p.TxnRef == orderId) is { } p ? new Scope(this, p) : null);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        private sealed class Scope(FakeRepo repo, Payment? payment) : IPaymentScope
        {
            private Payment? added;
            public Booking Booking => repo.Booking;
            public Payment? Payment { get; private set; } = payment;
            public void AddPayment(Payment newPayment) { added = newPayment; Payment = newPayment; }
            public Task CommitAsync(CancellationToken cancellationToken)
            {
                if (added is not null) { added.Id = ++repo.nextId; repo.Payments.Add(added); }
                repo.Commits++;
                return Task.CompletedTask;
            }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class FakeGateway : IPaymentGatewayClient
    {
        public bool Down { get; init; }
        public List<(string OrderId, long Amount)> Calls { get; } = [];
        public Task<GatewayBill> CreateBillAsync(string orderId, long amount, string orderInfo, CancellationToken cancellationToken)
        {
            if (Down) throw new PaymentGatewayException("down");
            Calls.Add((orderId, amount));
            return Task.FromResult(new GatewayBill("BILL_1", "https://qr.test/BILL_1"));
        }
    }

    private sealed class FakeSettings(string? commissionRate) : ISettingRepository
    {
        public Task<string?> GetValueAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(key == "commission_rate" ? commissionRate : null);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
