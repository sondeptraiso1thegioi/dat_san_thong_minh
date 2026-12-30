namespace DatSan.Api.Config;

/// <summary>
/// Cảnh báo thời tiết cho đơn đặt sân ngoài trời (Services/Implements/WeatherAlertService.cs).
/// SimulateCondition = "rain" | "hot" | "windy" | "nice" chỉ có tác dụng khi chạy Development, để demo lúc trời đang đẹp;
/// để trống thì dùng dự báo Open-Meteo thật.
/// </summary>
public sealed class WeatherAlertOptions
{
    public bool Enabled { get; init; } = true;
    /// <summary>Job quét bao lâu một lần.</summary>
    public int IntervalMinutes { get; init; } = 30;
    /// <summary>Chỉ gửi email cho đơn bắt đầu trong khoảng này tính từ bây giờ.</summary>
    public int HoursAhead { get; init; } = 24;
    public string SimulateCondition { get; init; } = "";
}
