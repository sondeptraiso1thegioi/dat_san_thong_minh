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
/// Luồng thanh toán giống Cinema: backend ký và tạo hóa đơn ở cổng giả lập → app hiện QR →
/// cổng callback có chữ ký → backend kiểm tra rồi xác nhận booking.
/// </summary>
public sealed class PaymentService(
    IPaymentRepository payments, IPaymentGatewayClient gateway, ISettingRepository settings,
    IOptions<PaymentGatewayOptions> options, TimeProvider clock) : IPaymentService
{
    public async Task<CheckoutResponse> StartCheckoutAsync(long userId, long bookingId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var now = clock.GetUtcNow();
        Payment payment;
        Booking booking;
        await using (var scope = await payments.LockForCheckoutAsync(bookingId, userId, cancellationToken)
            ?? throw new ApiException(404, "BOOKING_NOT_FOUND", "Không tìm thấy lượt đặt sân."))
        {
            booking = scope.Booking;
            if (booking.Status is "confirmed" or "completed")
                throw new ApiException(409, "ALREADY_PAID", "Lượt đặt sân này đã được thanh toán.");
            if (booking.Status != "pending")
                throw new ApiException(409, "BOOKING_NOT_PAYABLE", "Lượt đặt sân đã hủy nên không thể thanh toán.");
            if (BookingRules.EffectiveStatus(booking.Status, booking.HoldExpiresAt, now) == "expired")
                throw new ApiException(409, "HOLD_EXPIRED", "Đã hết thời gian giữ chỗ. Vui lòng chọn lại giờ chơi.");

            if (scope.Payment is { } open && open.Amount == booking.Price)
            {
                payment = open; // Bấm Thanh toán lần nữa: dùng lại hóa đơn đang chờ.
            }
            else
            {
                if (scope.Payment is { } stale) stale.Status = "failed";
                payment = new Payment
                {
                    Type = "booking", BookingId = booking.Id, Amount = booking.Price,
                    CommissionRate = PaymentRules.ParseCommissionRate(await settings.GetValueAsync("commission_rate", cancellationToken)),
                    Status = "pending", PayoutStatus = "none", TxnRef = PaymentRules.NewOrderId(booking.Id, now),
                };
                scope.AddPayment(payment);
            }
            await scope.CommitAsync(cancellationToken);
        }

        GatewayBill bill;
        try
        {
            bill = await gateway.CreateBillAsync(payment.TxnRef, payment.Amount,
                $"Thanh toan dat san Sun Sport #{booking.Id}", cancellationToken);
        }
        catch (PaymentGatewayException)
        {
            throw new ApiException(502, "PAYMENT_GATEWAY_UNAVAILABLE",
                "Chưa kết nối được cổng thanh toán. Hãy kiểm tra cổng thanh toán giả lập đang chạy rồi thử lại.");
        }
        if (payment.TransactionNo != bill.BillId)
        {
            payment.TransactionNo = bill.BillId;
            await payments.SaveChangesAsync(cancellationToken);
        }

        return new CheckoutResponse(
            Id(payment.Id), Id(booking.Id), payment.TxnRef, bill.BillId, payment.Amount, bill.QrUrl,
            payment.Status, booking.HoldExpiresAt, now);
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
        await using var scope = await payments.LockForCallbackAsync(request.OrderId, cancellationToken)
            ?? throw new ApiException(404, "PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch.");
        var payment = scope.Payment!;
        var booking = scope.Booking;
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
            await scope.CommitAsync(cancellationToken);
            return new PaymentCallbackResult("failed", "Thanh toán không thành công. Người chơi có thể thử lại khi còn thời gian giữ chỗ.");
        }

        if (BookingRules.EffectiveStatus(booking.Status, booking.HoldExpiresAt, now) != "pending")
        {
            // Tiền về khi giữ chỗ đã hết hạn hoặc booking đã hủy: không xác nhận sân.
            payment.Status = "failed";
            payment.ResponseCode = PaymentRules.ExpiredCode;
            await scope.CommitAsync(cancellationToken);
            return new PaymentCallbackResult("expired", "Giữ chỗ đã hết hạn hoặc đã hủy nên không xác nhận được sân.");
        }

        var rate = payment.CommissionRate
            ?? PaymentRules.ParseCommissionRate(await settings.GetValueAsync("commission_rate", cancellationToken));
        var (commission, owner) = PaymentRules.Split(payment.Amount, rate);
        payment.CommissionRate = rate;
        payment.CommissionAmount = commission;
        payment.OwnerAmount = owner;
        payment.Status = "paid";
        payment.PayoutStatus = "pending"; // Chờ chuyển tiền cho chủ sân.
        payment.ResponseCode = PaymentRules.SuccessCode;
        payment.PaidAt = now;
        booking.Status = "confirmed";
        await scope.CommitAsync(cancellationToken);
        return new PaymentCallbackResult("paid", "Thanh toán thành công, booking đã được xác nhận.");
    }

    private void EnsureConfigured()
    {
        if (!options.Value.IsConfigured)
            throw new ApiException(503, "PAYMENT_NOT_CONFIGURED",
                "Chưa cấu hình cổng thanh toán. Chạy scripts/setup-local.ps1 rồi khởi động lại backend và cổng thanh toán.");
    }

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
