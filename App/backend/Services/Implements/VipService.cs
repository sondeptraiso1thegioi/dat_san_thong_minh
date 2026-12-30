using System.Globalization;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>
/// Mua VIP theo cùng luồng thanh toán với đặt sân: tạo lượt mua 'pending' + payment 'pending' → cổng giả lập trả QR →
/// cổng callback có chữ ký → kích hoạt gói (nối tiếp sau gói đang chạy nếu có). Tiền VIP thuộc nền tảng.
/// </summary>
public sealed class VipService(
    IVipRepository vip, IPaymentGatewayClient gateway, IOptions<PaymentGatewayOptions> options, TimeProvider clock) : IVipService
{
    public const int HistoryLimit = 20;

    public async Task<OwnerVipOverviewDto> GetOverviewAsync(long ownerId, long venueId, CancellationToken cancellationToken)
    {
        var venue = await OwnedVenueAsync(ownerId, venueId, cancellationToken);
        var now = clock.GetUtcNow();
        var plans = await vip.GetPlansAsync(activeOnly: true, cancellationToken);
        var purchases = await vip.GetPurchasesAsync(venue.Id, HistoryLimit, cancellationToken);
        var active = purchases.Where(p => p.Status == "active" && p.EndAt > now).ToList();
        DateTimeOffset? activeUntil = active.Where(p => p.StartAt <= now).Select(p => p.EndAt).Max();
        // Lịch sử chỉ lấy 20 lượt gần nhất nên hạn xa nhất đọc thẳng từ DB.
        var paidUntil = await vip.GetLatestActiveEndAsync(venue.Id, cancellationToken);
        if (paidUntil <= now) paidUntil = null;
        return new OwnerVipOverviewDto(
            Id(venue.Id), venue.Name, venue.Status, venue.Status == "approved", activeUntil, paidUntil,
            plans.Select(ToDto).ToList(),
            purchases.Select(p => new OwnerVipPurchaseDto(Id(p.SubscriptionId), p.PlanName, p.DurationDays, p.Amount, p.Status,
                p.PaymentStatus, p.StartAt, p.EndAt, p.CreatedAt)).ToList(),
            now);
    }

    public async Task<VipCheckoutResponse> StartPurchaseAsync(
        long ownerId, long venueId, VipPurchaseRequest request, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var venue = await OwnedVenueAsync(ownerId, venueId, cancellationToken);
        if (venue.Status != "approved")
            throw new ApiException(409, "VENUE_NOT_APPROVED", "Chỉ cụm sân đã được duyệt mới mua được gói VIP.");
        if (!long.TryParse(request.PlanId, NumberStyles.None, CultureInfo.InvariantCulture, out var planId))
            throw new ApiException(400, "INVALID_PLAN", "Hãy chọn một gói VIP.");
        var plan = await vip.FindPlanAsync(planId, cancellationToken)
            ?? throw new ApiException(404, "PLAN_NOT_FOUND", "Không tìm thấy gói VIP.");
        if (!plan.IsActive)
            throw new ApiException(409, "PLAN_INACTIVE", "Gói VIP này đã ngừng bán. Vui lòng chọn gói khác.");
        if (plan.Price <= 0)
            throw new ApiException(409, "PLAN_INVALID", "Gói VIP chưa có giá hợp lệ.");

        var now = clock.GetUtcNow();
        var orderId = VipRules.NewOrderId(venue.Id, now);
        var (subscription, payment) = await vip.CreatePurchaseAsync(venue.Id, plan, orderId, now, cancellationToken);

        GatewayBill bill;
        try
        {
            bill = await gateway.CreateBillAsync(orderId, payment.Amount,
                $"Mua {plan.Name} cho {venue.Name}", cancellationToken);
        }
        catch (PaymentGatewayException)
        {
            // Lượt mua vẫn 'pending', job nền sẽ hủy sau 24 giờ; chủ sân bấm mua lại là tạo lượt mới.
            throw new ApiException(502, "PAYMENT_GATEWAY_UNAVAILABLE",
                "Chưa kết nối được cổng thanh toán. Hãy kiểm tra cổng thanh toán giả lập đang chạy rồi thử lại.");
        }
        payment.TransactionNo = bill.BillId;
        await vip.SaveChangesAsync(cancellationToken);

        return new VipCheckoutResponse(Id(payment.Id), Id(subscription.Id), orderId, bill.BillId, payment.Amount, bill.QrUrl,
            plan.Name, plan.DurationDays, venue.Name, now);
    }

    public async Task<VipPaymentStatusDto> GetPaymentStatusAsync(long ownerId, long paymentId, CancellationToken cancellationToken)
    {
        var row = await vip.GetPaymentAsync(paymentId, cancellationToken);
        if (row is null || row.OwnerId != ownerId)
            throw new ApiException(404, "PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch mua VIP.");
        return new VipPaymentStatusDto(Id(row.PaymentId), row.PaymentStatus, row.SubscriptionStatus, row.StartAt, row.EndAt);
    }

    public async Task<PaymentCallbackResult> HandleCallbackAsync(PaymentCallbackRequest request, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(request.OrderId) || string.IsNullOrWhiteSpace(request.BillId)
            || string.IsNullOrWhiteSpace(request.ResponseCode) || request.Amount <= 0)
            throw new ApiException(400, "INVALID_CALLBACK", "Dữ liệu callback không đầy đủ.");
        var data = PaymentSecurity.CallbackData(request.OrderId, request.Amount, request.BillId, request.ResponseCode);
        if (!PaymentSecurity.Verify(data, request.Signature, options.Value.SecretKey))
            throw new ApiException(400, "INVALID_SIGNATURE", "Chữ ký không hợp lệ. Giao dịch bị nghi ngờ giả mạo.");

        var now = clock.GetUtcNow();
        await using var scope = await vip.LockForCallbackAsync(request.OrderId, cancellationToken)
            ?? throw new ApiException(404, "PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch.");
        var payment = scope.Payment;
        var subscription = scope.Subscription;
        if (payment.Amount != request.Amount)
            throw new ApiException(400, "AMOUNT_MISMATCH", "Số tiền thanh toán không khớp với đơn hàng.");
        if (payment.TransactionNo is not null && payment.TransactionNo != request.BillId)
            throw new ApiException(400, "BILL_MISMATCH", "Mã hóa đơn không khớp với giao dịch.");
        if (payment.Status != "pending")
            return new PaymentCallbackResult("duplicate", "Giao dịch đã được xử lý trước đó.");

        payment.TransactionNo = request.BillId;
        if (request.ResponseCode != PaymentRules.SuccessCode)
        {
            payment.Status = "failed";
            payment.ResponseCode = request.ResponseCode;
            if (subscription.Status == "pending") subscription.Status = "cancelled";
            await scope.CommitAsync(cancellationToken);
            return new PaymentCallbackResult("failed", "Thanh toán không thành công. Chủ sân có thể mua lại.");
        }

        // Tiền đã về thì luôn kích hoạt, kể cả khi lượt mua đã bị job hủy vì quá hạn chờ.
        var (start, end) = VipRules.Period(scope.LatestActiveEnd, now, scope.DurationDays);
        subscription.StartAt = start;
        subscription.EndAt = end;
        subscription.Status = "active";
        payment.Status = "paid";
        payment.PaidAt = now;
        payment.ResponseCode = PaymentRules.SuccessCode;
        payment.CommissionAmount = payment.Amount; // Toàn bộ là doanh thu nền tảng.
        payment.OwnerAmount = 0;
        payment.PayoutStatus = "none";
        await scope.CommitAsync(cancellationToken);
        return new PaymentCallbackResult("paid", "Thanh toán thành công, gói VIP đã được kích hoạt.");
    }

    public async Task<IReadOnlyList<VipPlanDto>> ListPlansAsync(CancellationToken cancellationToken) =>
        (await vip.GetPlansAsync(activeOnly: false, cancellationToken)).Select(ToDto).ToList();

    public async Task<VipPlanDto> CreatePlanAsync(VipPlanInput input, CancellationToken cancellationToken)
    {
        var name = VipRules.ValidatePlan(input.Name, input.DurationDays, input.Price);
        var plan = new VipPlan { Name = name, DurationDays = input.DurationDays, Price = input.Price, IsActive = input.IsActive };
        await vip.AddPlanAsync(plan, cancellationToken);
        return ToDto(plan);
    }

    /// <summary>Đổi giá/thời hạn chỉ áp dụng cho lượt mua mới; lượt đã thanh toán giữ số tiền và thời hạn cũ.</summary>
    public async Task<VipPlanDto> UpdatePlanAsync(long planId, VipPlanInput input, CancellationToken cancellationToken)
    {
        var name = VipRules.ValidatePlan(input.Name, input.DurationDays, input.Price);
        var plan = await vip.FindPlanAsync(planId, cancellationToken)
            ?? throw new ApiException(404, "PLAN_NOT_FOUND", "Không tìm thấy gói VIP.");
        plan.Name = name;
        plan.DurationDays = input.DurationDays;
        plan.Price = input.Price;
        plan.IsActive = input.IsActive;
        await vip.SaveChangesAsync(cancellationToken);
        return ToDto(plan);
    }

    /// <summary>Một lượt dọn VIP cho job nền: gói hết hạn → expired, lượt mua chờ quá 24 giờ → cancelled.</summary>
    public static async Task<(int Expired, int Cancelled)> RunMaintenanceAsync(
        IVipRepository repository, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = await repository.ExpireEndedAsync(now, cancellationToken);
        var cancelled = await repository.CancelStalePendingAsync(now - VipRules.PendingLifetime, cancellationToken);
        return (expired, cancelled);
    }

    private async Task<VipVenueInfo> OwnedVenueAsync(long ownerId, long venueId, CancellationToken cancellationToken) =>
        await vip.GetOwnedVenueAsync(venueId, ownerId, cancellationToken)
            ?? throw new ApiException(404, "VENUE_NOT_FOUND", "Không tìm thấy cụm sân.");

    private void EnsureConfigured()
    {
        if (!options.Value.IsConfigured)
            throw new ApiException(503, "PAYMENT_NOT_CONFIGURED",
                "Chưa cấu hình cổng thanh toán. Chạy scripts/setup-local.ps1 rồi khởi động lại backend và cổng thanh toán.");
    }

    private static VipPlanDto ToDto(VipPlan p) => new(Id(p.Id), p.Name, p.DurationDays, p.Price, p.IsActive);
    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
