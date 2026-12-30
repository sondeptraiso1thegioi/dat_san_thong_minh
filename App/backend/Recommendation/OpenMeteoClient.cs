using System.Globalization;
using System.Text.Json;
using DatSan.Api.Config;
using DatSan.Api.Utils;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Recommendation;

public interface IWeatherProvider
{
    /// <summary>Dự báo theo giờ 7 ngày tới cho một tọa độ; null khi lỗi mạng/định dạng.</summary>
    Task<IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)>?> GetHourlyAsync(double lat, double lng, CancellationToken cancellationToken);
}

/// <summary>Gọi Open-Meteo (mục 7.4). Giờ trả về theo Asia/Ho_Chi_Minh nên gắn offset +07:00.</summary>
public sealed class OpenMeteoClient(HttpClient http, IOptions<WeatherOptions> options, ILogger<OpenMeteoClient> logger) : IWeatherProvider
{
    public const string HourlyFields = "precipitation_probability,temperature_2m,wind_speed_10m,uv_index";

    public static string BuildPath(double lat, double lng) =>
        "/v1/forecast?latitude=" + lat.ToString("0.####", CultureInfo.InvariantCulture)
        + "&longitude=" + lng.ToString("0.####", CultureInfo.InvariantCulture)
        + "&hourly=" + HourlyFields + "&timezone=Asia%2FHo_Chi_Minh&forecast_days=7";

    public async Task<IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)>?> GetHourlyAsync(
        double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            var url = options.Value.BaseUrl.TrimEnd('/') + BuildPath(lat, lng);
            using var response = await http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Open-Meteo trả {Status}; dùng điểm thời tiết trung tính.", (int)response.StatusCode);
                return null;
            }
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return Parse(doc.RootElement);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            logger.LogWarning(error, "Chưa lấy được dự báo Open-Meteo; dùng điểm thời tiết trung tính.");
            return null;
        }
    }

    /// <summary>Đọc khối "hourly" của Open-Meteo. Tách riêng để test với JSON mẫu.</summary>
    public static IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)>? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("hourly", out var hourly) || !hourly.TryGetProperty("time", out var times)
            || times.ValueKind != JsonValueKind.Array) return null;
        var rain = Column(hourly, "precipitation_probability");
        var temp = Column(hourly, "temperature_2m");
        var wind = Column(hourly, "wind_speed_10m");
        var uv = Column(hourly, "uv_index");
        var result = new List<(DateTimeOffset, HourlyForecast)>();
        var i = 0;
        foreach (var t in times.EnumerateArray())
        {
            if (t.ValueKind == JsonValueKind.String && DateTime.TryParseExact(t.GetString(), "yyyy-MM-dd'T'HH:mm",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                result.Add((new DateTimeOffset(local, VietnamTime.Offset),
                    new HourlyForecast(At(rain, i), At(temp, i), At(wind, i), At(uv, i))));
            i++;
        }
        return result;
    }

    private static List<double?>? Column(JsonElement hourly, string name) =>
        hourly.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null).ToList()
            : null;

    private static double? At(List<double?>? column, int index) => column is not null && index < column.Count ? column[index] : null;
}
