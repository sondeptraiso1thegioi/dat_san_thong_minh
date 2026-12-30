namespace DatSan.Api.DTOs;

/// <summary>Một sân con có mái che / trong nhà còn trống đúng khung giờ của đơn, cùng cụm sân và cùng môn.</summary>
public sealed record SwitchOptionDto(string CourtId, string CourtName, string Environment);

/// <summary>
/// Thời tiết lúc chơi của một đơn sân ngoài trời. Alert = true khi mưa, nắng nóng/UV cao hoặc gió mạnh;
/// Options là các sân đổi được miễn phí (giữ nguyên giá vì bảng giá tính theo cụm sân và môn).
/// Simulated = thời tiết đang giả lập (WeatherAlert:SimulateCondition, chỉ Development).
/// </summary>
public sealed record WeatherAlertDto(
    bool Alert, string Condition, string Title, string Message,
    double? RainProb, double? TempC, double? WindKmh, double? UvIndex, bool Simulated,
    IReadOnlyList<SwitchOptionDto> Options);

public sealed record SwitchCourtRequest(string CourtId);

/// <summary>Một dòng cảnh báo trên Trang chủ; bấm vào thì mở Chi tiết đặt sân để đổi sân.</summary>
public sealed record PlayerWeatherAlertDto(
    string BookingId, string VenueName, string CourtName, string Sport, DateTimeOffset StartAt,
    string Condition, string Title, string Detail, int Options, bool Simulated);

public sealed record WeatherAlertScanItemDto(string BookingId, string Condition, bool Emailed, int Options);

public sealed record WeatherAlertScanDto(int Checked, int Alerted, IReadOnlyList<WeatherAlertScanItemDto> Items);
