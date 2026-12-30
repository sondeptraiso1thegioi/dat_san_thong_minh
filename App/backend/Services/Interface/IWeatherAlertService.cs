using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IWeatherAlertService
{
    /// <summary>Thời tiết lúc chơi của đơn sân ngoài trời sắp tới; null nếu đơn không phải sân ngoài trời, đã qua hoặc ngoài 7 ngày dự báo.</summary>
    Task<WeatherAlertDto?> GetAlertAsync(long userId, long bookingId, CancellationToken cancellationToken);

    /// <summary>Banner Trang chủ: các đơn sân ngoài trời trong 3 ngày tới của người chơi gặp mưa / nắng nóng / gió mạnh.</summary>
    Task<IReadOnlyList<PlayerWeatherAlertDto>> GetMyAlertsAsync(long userId, CancellationToken cancellationToken);

    /// <summary>Đổi đơn sang sân con có mái che / trong nhà cùng cụm, cùng môn, cùng giờ; giữ nguyên giá.</summary>
    Task<BookingDetailDto> SwitchCourtAsync(long userId, long bookingId, long courtId, CancellationToken cancellationToken);

    /// <summary>Một lượt quét: gửi email cảnh báo cho các đơn sân ngoài trời trong WeatherAlert:HoursAhead giờ tới.</summary>
    Task<WeatherAlertScanDto> ScanAsync(CancellationToken cancellationToken);
}
