using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

/// <summary>Lịch đặt sân (F09, O2) và doanh thu (F10, O3) của chủ sân; chỉ đọc.</summary>
public interface IOwnerReportService
{
    /// <summary>Lưới booking theo sân con của một cụm sân trong một ngày (mặc định cụm sân đã duyệt đầu tiên, hôm nay).</summary>
    Task<OwnerScheduleResponse> GetScheduleAsync(long ownerId, long? venueId, DateOnly? date, CancellationToken cancellationToken);

    Task<IReadOnlyList<OwnerUpcomingBookingDto>> GetUpcomingAsync(long ownerId, long? venueId, int? limit, CancellationToken cancellationToken);

    /// <summary>Doanh thu theo ngày thanh toán, mặc định 30 ngày gần nhất.</summary>
    Task<OwnerRevenueResponse> GetRevenueAsync(long ownerId, DateOnly? from, DateOnly? to, long? venueId, CancellationToken cancellationToken);
}
