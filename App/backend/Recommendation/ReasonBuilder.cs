using System.Globalization;

namespace DatSan.Api.Recommendation;

/// <summary>Sinh câu lý do từ 1–2 thành phần đóng góp nhiều điểm nhất (mục 7.7).</summary>
public static class ReasonBuilder
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static (string Reason, string? Warning) Build(Candidate c, ScoreBreakdown b, WeatherCondition weather, ScoringContext context)
    {
        var w = context.Weights;
        // Thứ tự khai báo quyết định khi bằng điểm: thời tiết, thói quen, khoảng cách rồi mới đến giờ
        // (giờ khớp thường giống nhau ở mọi gợi ý nên ít thông tin nhất).
        var parts = new List<(double Value, string Text)>();
        // Thời tiết chỉ thành lý do khi có dự báo và điểm W thật sự cao.
        if (weather != WeatherCondition.Unknown && b.W >= 0.6)
            parts.Add((w.Weather * b.W, WeatherText(c, weather)));
        parts.Add((w.Habit * b.H, "Sân bạn hay đặt"));
        parts.Add((w.Distance * b.G, $"Cách {FormatKm(c.DistanceKm)}"));
        parts.Add((w.Time * b.T, TimeText(c.Hour, context.DesiredHour)));

        var top = parts.Where(p => p.Value > 0).OrderByDescending(p => Math.Round(p.Value, 9)).Take(2).Select(p => p.Text).ToList();
        if (top.Count == 0) top.Add($"Cách {FormatKm(c.DistanceKm)}");
        var reason = string.Join(", ", top.Select((text, i) => i == 0 ? text : LowerFirst(text)));

        string? warning = weather switch
        {
            WeatherCondition.Rain when !c.Sheltered => $"Sân ngoài trời, có thể mưa ({Percent(c.Forecast?.RainProb)})",
            WeatherCondition.Hot when !c.Sheltered => $"Sân ngoài trời, trời nắng nóng{TempSuffix(c.Forecast)}",
            WeatherCondition.Windy when !c.Sheltered => $"Sân ngoài trời, gió mạnh {Number(c.Forecast?.WindKmh)} km/h",
            _ => null,
        };
        return (reason, warning);
    }

    public static string FormatKm(double km) => $"{km.ToString("0.#", Vi)} km";

    private static string TimeText(int hour, int desired) =>
        hour == desired ? "Đúng giờ bạn muốn"
        : hour < desired ? $"Sớm hơn {desired - hour} giờ so với giờ bạn muốn"
        : $"Muộn hơn {hour - desired} giờ so với giờ bạn muốn";

    private static string WeatherText(Candidate c, WeatherCondition weather)
    {
        var at = $"lúc {c.Hour:00}:00";
        var cover = c.Environment == "indoor" ? "Trong nhà" : "Có mái che";
        return weather switch
        {
            WeatherCondition.Rain => $"{cover}, dự báo mưa {Percent(c.Forecast?.RainProb)} {at}",
            WeatherCondition.Hot => $"{cover}, tránh nắng nóng{TempSuffix(c.Forecast)} {at}",
            WeatherCondition.Windy => $"{cover}, tránh gió mạnh {Number(c.Forecast?.WindKmh)} km/h {at}",
            _ => c.Sheltered ? $"Thời tiết ổn {at}" : $"Trời đẹp {at}{TempSuffix(c.Forecast)}",
        };
    }

    private static string Percent(double? value) => value is double v ? $"{Math.Round(v):0}%" : "cao";
    private static string Number(double? value) => value is double v ? Math.Round(v).ToString("0", Vi) : "?";
    private static string TempSuffix(HourlyForecast? f) => f?.TempC is double t ? $" ({Math.Round(t):0}°C)" : "";
    private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLower(text[0], Vi) + text[1..];
}
