using System.Globalization;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;

namespace DatSan.Api.Services.Implements;

public sealed class AdminFinanceService(IAdminFinanceRepository finance, TimeProvider clock) : IAdminFinanceService
{
    public const int MaxPayoutBatch = 500;

    public async Task<AdminRefundListResponse> ListRefundsAsync(string? status, CancellationToken cancellationToken)
    {
        var wanted = string.IsNullOrWhiteSpace(status) ? "refund_pending" : status.Trim();
        if (wanted is not ("refund_pending" or "refunded"))
            throw new ApiException(400, "INVALID_STATUS", "Trạng thái phải là refund_pending hoặc refunded.");

        var pending = await finance.ListRefundsAsync("refund_pending", cancellationToken);
        var rows = wanted == "refund_pending" ? pending : await finance.ListRefundsAsync("refunded", cancellationToken);
        // Chờ hoàn: lâu nhất trước (xử lý theo thứ tự); đã hoàn: mới nhất trước.
        var ordered = wanted == "refund_pending"
            ? rows.OrderBy(r => r.PaidAt).ThenBy(r => r.PaymentId)
            : rows.OrderByDescending(r => r.PaidAt).ThenByDescending(r => r.PaymentId);
        return new AdminRefundListResponse(
            pending.Count, pending.Sum(r => r.Amount),
            ordered.Select(r => new AdminRefundDto(
                Id(r.PaymentId), Id(r.BookingId), r.Amount, r.Status, r.PlayerName, r.PlayerPhone, r.PlayerEmail,
                r.VenueName, r.OwnerName, r.CourtName, r.Sport, r.StartAt, r.EndAt, r.CancelReason, r.PaidAt,
                r.OrderId, r.TransactionNo)).ToList());
    }

    public async Task<AdminRefundResult> CompleteRefundAsync(long paymentId, CancellationToken cancellationToken)
    {
        var payment = await finance.GetBookingPaymentAsync(paymentId, cancellationToken)
            ?? throw new ApiException(404, "PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch.");
        if (payment.Status == "refunded")
            throw new ApiException(409, "ALREADY_REFUNDED", "Khoản này đã được đánh dấu hoàn tiền.");
        if (payment.Status != "refund_pending")
            throw new ApiException(409, "NOT_REFUND_PENDING", "Khoản này không ở trạng thái chờ hoàn tiền.");

        payment.Status = "refunded"; // payout_status giữ nguyên ('none' hoặc 'paid'), đúng ck_payments_payout_state.
        await finance.SaveChangesAsync(cancellationToken);
        return new AdminRefundResult(Id(payment.Id), payment.Status);
    }

    public async Task<AdminPayoutListResponse> ListPayoutsAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = await finance.ListPendingPayoutsAsync(null, cancellationToken);
        var owners = rows.GroupBy(r => r.OwnerId).Select(g =>
        {
            var first = g.First();
            var items = g.Select(r => ToItem(r, now)).OrderByDescending(i => i.Eligible).ThenBy(i => i.EndAt).ToList();
            var eligible = items.Where(i => i.Eligible).ToList();
            var upcoming = items.Where(i => !i.Eligible).ToList();
            return new AdminPayoutOwnerDto(
                Id(first.OwnerId), first.OwnerName, first.OwnerEmail, first.OwnerPhone,
                eligible.Sum(i => i.OwnerAmount), eligible.Count, upcoming.Sum(i => i.OwnerAmount), upcoming.Count, items);
        })
        .OrderByDescending(o => o.EligibleAmount).ThenBy(o => o.OwnerName, VenueCards.NameOrder)
        .ToList();
        return new AdminPayoutListResponse(owners.Sum(o => o.EligibleAmount), owners.Sum(o => o.EligibleCount), owners, now);
    }

    public async Task<AdminPayoutResult> PayOwnerAsync(long ownerId, AdminPayoutRequest request, CancellationToken cancellationToken)
    {
        var ids = new HashSet<long>();
        foreach (var raw in request.PaymentIds ?? [])
        {
            if (!long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                throw new ApiException(400, "INVALID_PAYMENTS", "Mã giao dịch không hợp lệ.");
            ids.Add(id);
        }
        if (ids.Count == 0 || ids.Count > MaxPayoutBatch)
            throw new ApiException(400, "INVALID_PAYMENTS", $"Chọn từ 1 đến {MaxPayoutBatch} khoản cần chuyển.");

        var now = clock.GetUtcNow();
        var pending = (await finance.ListPendingPayoutsAsync(ownerId, cancellationToken)).ToDictionary(r => r.PaymentId);
        if (!ids.All(pending.ContainsKey))
            throw new ApiException(409, "PAYOUT_CHANGED", "Danh sách khoản chờ chuyển đã thay đổi. Vui lòng tải lại rồi chọn lại.");
        if (ids.Any(id => pending[id].EndAt > now))
            throw new ApiException(409, "PAYOUT_NOT_ELIGIBLE",
                "Chỉ chuyển tiền cho lượt đã chơi xong, vì người chơi còn được hủy và hoàn tiền trước giờ chơi.");

        var payments = await finance.GetPaymentsAsync(ids, cancellationToken);
        if (payments.Count != ids.Count || payments.Any(p => p.Status != "paid" || p.PayoutStatus != "pending"))
            throw new ApiException(409, "PAYOUT_CHANGED", "Danh sách khoản chờ chuyển đã thay đổi. Vui lòng tải lại rồi chọn lại.");
        foreach (var payment in payments) payment.PayoutStatus = "paid";
        await finance.SaveChangesAsync(cancellationToken);
        return new AdminPayoutResult(Id(ownerId), payments.Count, payments.Sum(p => p.OwnerAmount));
    }

    private static AdminPayoutItemDto ToItem(PayoutRow r, DateTimeOffset now) => new(
        Id(r.PaymentId), Id(r.BookingId), r.VenueName, r.CourtName, r.Sport, r.PlayerName, r.StartAt, r.EndAt,
        r.Amount, r.Commission, r.OwnerAmount, r.PaidAt, r.EndAt <= now);

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
