namespace DatSan.Api.Models;

// Maps existing dbo.payments. type 'booking' dùng BookingId, type 'vip' dùng VipSubscriptionId.
// status: pending|paid|failed|refund_pending|refunded; payout_status: none|pending|paid.
// Cổng giả lập dùng lại các cột vnp_*: TxnRef = orderId, TransactionNo = billId, ResponseCode = mã kết quả.
public sealed class Payment
{
    public long Id { get; set; }
    public string Type { get; set; } = "";
    public long? BookingId { get; set; }
    public long? VipSubscriptionId { get; set; }
    public long Amount { get; set; }
    public decimal? CommissionRate { get; set; }
    public long CommissionAmount { get; set; }
    public long OwnerAmount { get; set; }
    public string Status { get; set; } = "";
    public string PayoutStatus { get; set; } = "";
    public string TxnRef { get; set; } = "";
    public string? TransactionNo { get; set; }
    public string? ResponseCode { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
