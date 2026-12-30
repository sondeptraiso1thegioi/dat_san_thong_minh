namespace DatSan.Api.Models;

// Maps existing dbo.weather_cache (khóa chính venue_id + forecast_hour). Không tạo/sửa bảng.
public sealed class WeatherCache
{
    public long VenueId { get; set; }
    public DateTimeOffset ForecastHour { get; set; }
    public short? RainProb { get; set; }
    public decimal? TempC { get; set; }
    public decimal? WindKmh { get; set; }
    public decimal? UvIndex { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}
