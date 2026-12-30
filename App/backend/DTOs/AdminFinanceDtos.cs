namespace DatSan.Api.DTOs;

/// <summary>Khoản cần hoàn (refund_pending) hoặc đã hoàn (refunded) cho người chơi. OrderId/TransactionNo: mã giao dịch ở cổng thanh toán.</summary>
public sealed record AdminRefundDto(
    string PaymentId, string BookingId, long Amount, string Status,
    string PlayerName, string? PlayerPhone, string PlayerEmail,
    string VenueName, string OwnerName, string CourtName, string Sport,
    DateTimeOffset StartAt, DateTimeOffset EndAt, string? CancelReason, DateTimeOffset PaidAt,
    string OrderId, string? TransactionNo);

/// <summary>PendingCount/PendingAmount luôn là số khoản đang chờ hoàn, kể cả khi đang xem danh sách đã hoàn.</summary>
public sealed record AdminRefundListResponse(int PendingCount, long PendingAmount, IReadOnlyList<AdminRefundDto> Items);

public sealed record AdminRefundResult(string PaymentId, string Status);

/// <summary>Eligible = lượt đã chơi xong (qua giờ kết thúc) nên được chuyển tiền cho chủ sân.</summary>
public sealed record AdminPayoutItemDto(
    string PaymentId, string BookingId, string VenueName, string CourtName, string Sport, string PlayerName,
    DateTimeOffset StartAt, DateTimeOffset EndAt, long Amount, long Commission, long OwnerAmount, DateTimeOffset PaidAt, bool Eligible);

public sealed record AdminPayoutOwnerDto(
    string OwnerId, string OwnerName, string OwnerEmail, string? OwnerPhone,
    long EligibleAmount, int EligibleCount, long UpcomingAmount, int UpcomingCount, IReadOnlyList<AdminPayoutItemDto> Items);

public sealed record AdminPayoutListResponse(long EligibleAmount, int EligibleCount, IReadOnlyList<AdminPayoutOwnerDto> Owners, DateTimeOffset ServerNow);

/// <summary>Đúng các khoản admin đã xem và đồng ý chuyển (không chuyển "tất cả" mù quáng).</summary>
public sealed class AdminPayoutRequest
{
    public IReadOnlyList<string>? PaymentIds { get; init; }
}

public sealed record AdminPayoutResult(string OwnerId, int Count, long Amount);
