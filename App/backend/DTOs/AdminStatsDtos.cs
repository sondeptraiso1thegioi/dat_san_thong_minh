namespace DatSan.Api.DTOs;

/// <summary>
/// Bookings/BookedHours: booking đã thanh toán (confirmed/completed) có giờ chơi trong khoảng.
/// Gross/Commission/Payments: payment 'paid' có ngày thanh toán trong khoảng.
/// CancelledAfterPayment: booking trong khoảng bị hủy sau khi đã trả tiền (đang/đã hoàn tiền).
/// VipRevenue/VipPurchases: tiền bán gói VIP (thuộc trọn nền tảng) theo ngày thanh toán; không cộng vào Gross/Commission.
/// </summary>
public sealed record AdminStatsTotalsDto(
    int Bookings, int BookedHours, long Gross, long Commission, int Payments, int CancelledAfterPayment, int NewPlayers, int NewOwners,
    long VipRevenue, int VipPurchases);

public sealed record AdminStatsDayDto(DateOnly Date, int Bookings, int BookedHours, long Gross, long Commission);

/// <summary>BookedHours: số giờ-sân đã bán rơi vào khung giờ này (booking 18–20h tính cho 18h và 19h).</summary>
public sealed record AdminStatsHourDto(int Hour, int BookedHours);

/// <summary>Amount: tổng giá các booking đã thanh toán có giờ chơi trong khoảng.</summary>
public sealed record AdminStatsVenueDto(string VenueId, string VenueName, string OwnerName, int Bookings, int BookedHours, long Amount);

public sealed record AdminStatsSportDto(string Sport, int Bookings, int BookedHours);

/// <summary>Lưu lượng đặt sân (F13) theo ngày, khung giờ, cụm sân và môn; From/To theo giờ Việt Nam, tính cả hai đầu.</summary>
public sealed record AdminStatsResponse(
    DateOnly From, DateOnly To, AdminStatsTotalsDto Totals, IReadOnlyList<AdminStatsDayDto> Days,
    IReadOnlyList<AdminStatsHourDto> Hours, IReadOnlyList<AdminStatsVenueDto> Venues, IReadOnlyList<AdminStatsSportDto> Sports,
    DateTimeOffset ServerNow);
