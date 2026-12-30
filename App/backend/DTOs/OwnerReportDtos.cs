namespace DatSan.Api.DTOs;

/// <summary>Cụm sân để chọn trong Lịch đặt / Doanh thu. Status: pending | approved | rejected | deleted.</summary>
public sealed record OwnerVenueOptionDto(string Id, string Name, string Status);

/// <summary>
/// Booking đang chiếm sân trong lưới ngày. Status: pending (đang giữ chỗ, còn hạn) | confirmed | completed.
/// Chủ sân được xem tên và SĐT người đặt để liên hệ.
/// </summary>
public sealed record OwnerScheduleBookingDto(
    string Id, int StartHour, int Hours, DateTimeOffset StartAt, DateTimeOffset EndAt, string Status, long Price,
    string? PaymentStatus, string PlayerName, string? PlayerPhone, DateTimeOffset? HoldExpiresAt);

public sealed record OwnerScheduleCourtDto(
    string Id, string Name, string Sport, string Environment, bool IsActive, IReadOnlyList<OwnerScheduleBookingDto> Bookings);

/// <summary>BookedHours / OpenHours tính trên các sân con đang hoạt động; ConfirmedAmount = tổng giá các booking đã xác nhận trong ngày.</summary>
public sealed record OwnerScheduleSummaryDto(int Bookings, int BookedHours, int OpenHours, long ConfirmedAmount, int PendingHolds);

/// <summary>VenueId null khi chủ sân chưa có cụm sân nào.</summary>
public sealed record OwnerScheduleResponse(
    IReadOnlyList<OwnerVenueOptionDto> Venues, string? VenueId, DateOnly Date, IReadOnlyList<int> Hours,
    IReadOnlyList<OwnerScheduleCourtDto> Courts, OwnerScheduleSummaryDto Summary, DateTimeOffset ServerNow);

public sealed record OwnerUpcomingBookingDto(
    string Id, string VenueId, string VenueName, string CourtName, string Sport, DateTimeOffset StartAt, DateTimeOffset EndAt,
    string Status, long Price, string? PaymentStatus, string PlayerName, string? PlayerPhone);

/// <summary>
/// Gross/Commission/Net/Bookings chỉ tính payment 'paid' (đã trừ khoản hoàn/chờ hoàn). Net = phần chủ sân nhận.
/// PayoutPending/PayoutPaid: phần Net đang chờ nền tảng chuyển / đã chuyển. Refunds: khoản hoàn hoặc chờ hoàn, tách riêng.
/// </summary>
public sealed record OwnerRevenueTotalsDto(
    long Gross, long Commission, long Net, int Bookings, long PayoutPending, long PayoutPaid, long Refunds, int RefundCount);

public sealed record OwnerRevenueDayDto(DateOnly Date, long Gross, long Net, int Bookings);

public sealed record OwnerRevenueVenueDto(string VenueId, string VenueName, long Gross, long Net, int Bookings);

/// <summary>Status: paid | refund_pending | refunded. PaidAt quyết định giao dịch thuộc ngày nào.</summary>
public sealed record OwnerRevenueTransactionDto(
    string PaymentId, string BookingId, string VenueName, string CourtName, string Sport, string PlayerName,
    DateTimeOffset StartAt, DateTimeOffset EndAt, long Amount, long Commission, long OwnerAmount,
    string Status, string PayoutStatus, DateTimeOffset PaidAt);

/// <summary>Doanh thu theo ngày thanh toán (giờ Việt Nam), From/To tính cả hai đầu.</summary>
public sealed record OwnerRevenueResponse(
    IReadOnlyList<OwnerVenueOptionDto> Venues, string? VenueId, DateOnly From, DateOnly To, OwnerRevenueTotalsDto Totals,
    IReadOnlyList<OwnerRevenueDayDto> Days, IReadOnlyList<OwnerRevenueVenueDto> ByVenue,
    IReadOnlyList<OwnerRevenueTransactionDto> Transactions, bool TransactionsTruncated, DateTimeOffset ServerNow);
