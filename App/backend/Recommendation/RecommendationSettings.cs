using System.Globalization;
using System.Text.Json;

namespace DatSan.Api.Recommendation;

/// <summary>Trọng số chấm điểm (ai_settings.weights). score = G·distance + T·time + W·weather + H·habit − P·price.</summary>
public sealed record ScoreWeights(double Distance, double Time, double Weather, double Habit, double Price)
{
    public static readonly ScoreWeights Default = new(0.30, 0.25, 0.25, 0.10, 0.10);

    /// <summary>Đọc JSON {"distance":..,"time":..}; thiếu hoặc sai khóa nào thì dùng giá trị mặc định của khóa đó.</summary>
    public static ScoreWeights Parse(string? json)
    {
        var o = SettingJson.Object(json);
        return new ScoreWeights(
            SettingJson.Number(o, "distance", Default.Distance, 0, 1),
            SettingJson.Number(o, "time", Default.Time, 0, 1),
            SettingJson.Number(o, "weather", Default.Weather, 0, 1),
            SettingJson.Number(o, "habit", Default.Habit, 0, 1),
            SettingJson.Number(o, "price", Default.Price, 0, 1));
    }
}

/// <summary>Điểm W cho một loại thời tiết, tách sân có mái (indoor/covered) và ngoài trời.</summary>
public sealed record WeatherScore(double Sheltered, double Outdoor);

/// <summary>Ngưỡng và bảng điểm thời tiết (ai_settings.weather_rules), xét theo thứ tự mưa → nóng/UV → gió → đẹp.</summary>
public sealed record WeatherRules(
    double RainProbThreshold, double HotTempC, double UvIndexThreshold, double WindKmhThreshold,
    WeatherScore Rain, WeatherScore Hot, WeatherScore Windy, WeatherScore Nice)
{
    /// <summary>Không có dự báo (lỗi API, ngoài 7 ngày): W = 0.5 cho mọi sân.</summary>
    public const double UnknownScore = 0.5;

    public static readonly WeatherRules Default = new(
        50, 35, 8, 30, new(1.0, 0.0), new(0.8, 0.3), new(0.8, 0.3), new(0.6, 1.0));

    public static WeatherRules Parse(string? json)
    {
        var o = SettingJson.Object(json);
        var scores = o is { } root && root.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Object ? s : (JsonElement?)null;
        return new WeatherRules(
            SettingJson.Number(o, "rain_prob_threshold", Default.RainProbThreshold, 0, 100),
            SettingJson.Number(o, "hot_temp_c", Default.HotTempC, -20, 60),
            SettingJson.Number(o, "uv_index_threshold", Default.UvIndexThreshold, 0, 20),
            SettingJson.Number(o, "wind_kmh_threshold", Default.WindKmhThreshold, 0, 200),
            Score(scores, "rain", Default.Rain), Score(scores, "hot", Default.Hot),
            Score(scores, "windy", Default.Windy), Score(scores, "nice", Default.Nice));
    }

    private static WeatherScore Score(JsonElement? scores, string key, WeatherScore fallback)
    {
        if (scores is not { } s || !s.TryGetProperty(key, out var item) || item.ValueKind != JsonValueKind.Object) return fallback;
        return new WeatherScore(
            SettingJson.Number(item, "sheltered", fallback.Sheltered, 0, 1),
            SettingJson.Number(item, "outdoor", fallback.Outdoor, 0, 1));
    }
}

/// <summary>Đọc giá trị JSON của ai_settings an toàn: lỗi định dạng không làm hỏng gợi ý, chỉ dùng mặc định.</summary>
public static class SettingJson
{
    public static JsonElement? Object(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    public static double Number(JsonElement? obj, string key, double fallback, double min, double max) =>
        obj is { } o && o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= min && d <= max ? d : fallback;

    /// <summary>Giá trị vô hướng như 5 hoặc "5" (time_window_hours, top_k).</summary>
    public static int Int(string? json, int fallback, int min, int max)
    {
        var text = json?.Trim().Trim('"');
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max ? n : fallback;
    }
}
