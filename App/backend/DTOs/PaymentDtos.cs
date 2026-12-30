namespace DatSan.Api.DTOs;

/// <summary>Hóa đơn đang chờ thanh toán của một booking; ExpiresAt = hạn giữ chỗ.</summary>
public sealed record CheckoutResponse(
    string PaymentId, string BookingId, string OrderId, string BillId, long Amount, string QrUrl,
    string Status, DateTimeOffset? ExpiresAt, DateTimeOffset ServerNow);

/// <summary>Cổng giả lập gọi về khi khách "quét QR". ResponseCode "00" = thành công.</summary>
public sealed class PaymentCallbackRequest
{
    public string? OrderId { get; init; }
    public long Amount { get; init; }
    public string? BillId { get; init; }
    public string? ResponseCode { get; init; }
    public string? Signature { get; init; }
}

/// <summary>Outcome: paid | failed | expired | duplicate.</summary>
public sealed record PaymentCallbackResult(string Outcome, string Message);
