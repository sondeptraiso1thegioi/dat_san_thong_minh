namespace DatSan.Api.DTOs;

/// <summary>
/// Doanh thu nền tảng = hoa hồng các lượt đặt sân đã thanh toán + tiền bán gói VIP, tính theo ngày thanh toán (giờ Việt Nam).
/// Khoản đặt sân đã hoàn/chờ hoàn không tính; RefundCount/RefundedCommission để admin biết phần hoa hồng đã mất.
/// </summary>
public sealed record AdminRevenueTotalsDto(
    long Total, long BookingCommission, long BookingGross, int BookingPayments, long VipRevenue, int VipPurchases,
    int RefundCount, long RefundedCommission);

public sealed record AdminRevenueDayDto(DateOnly Date, long Commission, long Vip, long Total);

public sealed record AdminRevenueVenueDto(
    string VenueId, string VenueName, string OwnerName, int Bookings, long Commission, long Vip, long Total);

public sealed record AdminRevenuePlanDto(string PlanName, int Purchases, long Amount);

/// <summary>Type: booking | vip. Status: paid | refund_pending | refunded. PlatformAmount: phần nền tảng giữ (0 nếu đã hoàn).</summary>
public sealed record AdminRevenueTransactionDto(
    string PaymentId, string Type, string Status, string VenueName, string OwnerName, string Detail,
    long Amount, long PlatformAmount, DateTimeOffset PaidAt);

public sealed record AdminRevenueResponse(
    DateOnly From, DateOnly To, AdminRevenueTotalsDto Totals, IReadOnlyList<AdminRevenueDayDto> Days,
    IReadOnlyList<AdminRevenueVenueDto> Venues, IReadOnlyList<AdminRevenuePlanDto> Plans,
    IReadOnlyList<AdminRevenueTransactionDto> Transactions, bool TransactionsTruncated, DateTimeOffset ServerNow);
