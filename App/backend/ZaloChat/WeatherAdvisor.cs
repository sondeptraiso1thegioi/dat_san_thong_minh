using System.Globalization;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Utils;

namespace DatSan.Api.ZaloChat;

/// <summary>Một sân con có thể gợi ý: tên cụm sân, môn, môi trường (indoor | covered | outdoor).</summary>
public sealed record CourtOption(long VenueId, string VenueName, string Sport, string Environment);

public sealed record WeatherAdvice(
    DateOnly Date, int Hour, WeatherCondition Condition, HourlyForecast? Forecast, bool OutOfRange,
    IReadOnlyList<string> Preferred, IReadOnlyList<CourtOption> Suggestions, string Text);

public interface IWeatherAdvisor
{
    /// <summary>Dự báo thời tiết tại các cụm sân lúc khách muốn chơi và khuyên chọn sân trong nhà / mái che / ngoài trời.</summary>
    Task<WeatherAdvice> AdviseAsync(string? sport, DateOnly? date, int? hour, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>
/// Dùng lại hạ tầng thời tiết của module gợi ý: dự báo Open-Meteo qua weather_cache, ngưỡng mưa/nóng/gió trong
/// ai_settings.weather_rules, và cột environment của từng sân con. Không gọi mạng nếu cache còn mới.
/// </summary>
public sealed class WeatherAdvisor(IVenueRepository venues, IWeatherForecastService weather, ISettingRepository settings) : IWeatherAdvisor
{
    public const int MaxVenues = 12;

    public async Task<WeatherAdvice> AdviseAsync(string? sport, DateOnly? date, int? hour, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (day, h) = WeatherAdviceRules.ResolveTime(date, hour, VietnamTime.ToLocal(now));
        var summaries = await venues.GetApprovedSummariesAsync(now, cancellationToken);
        var names = summaries.ToDictionary(v => v.Id);
        var options = (await venues.GetActiveCourtsAsync(cancellationToken))
            .Where(c => names.ContainsKey(c.VenueId) && (sport is null || c.Sport == sport))
            .Select(c => new CourtOption(c.VenueId, names[c.VenueId].Name, c.Sport, c.Environment))
            .ToList();
        var rules = WeatherRules.Parse(await settings.GetValueAsync("weather_rules", cancellationToken));

        HourlyForecast? forecast = null;
        var outOfRange = day > BookingRules.Today(now).AddDays(WeatherForecastService.ForecastDays - 1);
        if (!outOfRange)
        {
            var points = options.Select(o => o.VenueId).Distinct().Take(MaxVenues)
                .Select(id => new VenuePoint(id, names[id].Lat, names[id].Lng)).ToList();
            if (points.Count == 0) // chưa có sân đúng môn: vẫn báo thời tiết theo các cụm sân đang hoạt động
                points = summaries.Take(MaxVenues).Select(v => new VenuePoint(v.Id, v.Lat, v.Lng)).ToList();
            var start = BookingRules.SlotStart(day, h);
            var found = await weather.GetAsync(points, [start], cancellationToken);
            forecast = WeatherAdviceRules.Average(found.Values.ToList());
        }
        return WeatherAdviceRules.Build(sport, day, h, forecast, outOfRange, rules, options);
    }
}

/// <summary>Luật tư vấn (hàm thuần, có test): chọn môi trường sân theo điều kiện thời tiết và soạn câu trả lời.</summary>
public static class WeatherAdviceRules
{
    /// <summary>Không nói giờ thì lấy 18:00 (giờ chơi phổ biến); hôm nay đã quá 18h thì lấy giờ kế tiếp, quá 22h thì sang mai.</summary>
    public const int DefaultHour = 18;

    public static (DateOnly Date, int Hour) ResolveTime(DateOnly? date, int? hour, DateTimeOffset localNow)
    {
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var day = date ?? today;
        if (hour is int h) return (day, h);
        if (day != today || localNow.Hour < DefaultHour) return (day, DefaultHour);
        return localNow.Hour < 22 ? (day, localNow.Hour + 1) : (date is null ? today.AddDays(1) : day, date is null ? DefaultHour : 22);
    }

    /// <summary>Trung bình dự báo của các cụm sân (cùng một thành phố nên chênh lệch nhỏ).</summary>
    public static HourlyForecast? Average(IReadOnlyList<HourlyForecast> list)
    {
        if (list.Count == 0) return null;
        static double? Avg(IEnumerable<double?> xs) { var v = xs.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return v.Count == 0 ? null : v.Average(); }
        return new HourlyForecast(Avg(list.Select(f => f.RainProb)), Avg(list.Select(f => f.TempC)),
            Avg(list.Select(f => f.WindKmh)), Avg(list.Select(f => f.UvIndex)));
    }

    public static IReadOnlyList<string> Preferred(WeatherCondition condition) => condition switch
    {
        WeatherCondition.Nice => ["outdoor", "covered", "indoor"],
        _ => ["indoor", "covered"], // mưa, nóng/UV cao, gió mạnh, không có dự báo
    };

    public static string EnvironmentName(string environment) => environment switch
    {
        "indoor" => "trong nhà", "covered" => "mái che", "outdoor" => "ngoài trời", _ => environment,
    };

    public static WeatherAdvice Build(string? sport, DateOnly date, int hour, HourlyForecast? forecast, bool outOfRange,
        WeatherRules rules, IReadOnlyList<CourtOption> options)
    {
        var condition = outOfRange ? WeatherCondition.Unknown : WeatherScoring.Score(forecast, false, rules).Condition;
        var preferred = Preferred(condition);
        var when = $"{KeywordQueryParser.WeekdayName(date.DayOfWeek)} {date.ToString("dd/MM", CultureInfo.InvariantCulture)} lúc {hour:00}:00";
        var lines = new List<string>();

        if (outOfRange)
            lines.Add($"Hiện chỉ có dự báo thời tiết trong {WeatherForecastService.ForecastDays} ngày tới nên chưa biết thời tiết {when}.");
        else if (condition == WeatherCondition.Unknown)
            lines.Add($"Chưa lấy được dự báo thời tiết cho {when}.");
        else
            lines.Add($"Dự báo {when} tại khu vực các sân: {Describe(forecast!)}.");

        lines.Add(condition switch
        {
            WeatherCondition.Rain => "Khả năng mưa cao, nên chọn sân trong nhà. Sân mái che vẫn chơi được nhưng có thể bị tạt nếu mưa kèm gió; tránh sân ngoài trời.",
            WeatherCondition.Hot => "Trời nắng nóng hoặc tia UV cao, nên chọn sân trong nhà hoặc mái che. Nếu thích sân ngoài trời thì chọn khung sau 17h.",
            WeatherCondition.Windy => "Gió khá mạnh, nên chọn sân trong nhà; tennis và pickleball có thể chọn sân mái che. Sân ngoài trời bóng sẽ bị lệch.",
            WeatherCondition.Nice => "Thời tiết đẹp, sân ngoài trời chơi thoải mái và thoáng; sân mái che hay trong nhà cũng đều ổn.",
            _ => "Để chắc chắn, bạn nên chọn sân trong nhà hoặc mái che.",
        });
        if (condition == WeatherCondition.Nice && sport is "badminton" or "table_tennis")
            lines.Add("Lưu ý: cầu lông và bóng bàn thường chỉ có sân trong nhà vì cầu/bóng rất nhẹ, dễ bay theo gió.");

        // Gợi ý tối đa 3 cụm sân theo thứ tự môi trường ưu tiên; mỗi cụm lấy môi trường tốt nhất nó có.
        var suggestions = options
            .Where(o => preferred.Contains(o.Environment))
            .GroupBy(o => o.VenueId)
            .Select(g => g.OrderBy(o => Rank(preferred, o.Environment)).First())
            .OrderBy(o => Rank(preferred, o.Environment)).ThenBy(o => o.VenueName, StringComparer.Ordinal)
            .Take(3).ToList();
        if (suggestions.Count > 0)
            lines.Add("Sân phù hợp: " + string.Join(", ", suggestions.Select(o => $"{o.VenueName} ({EnvironmentName(o.Environment)})")) + ".");
        else if (sport is not null)
            lines.Add($"Hiện chưa có sân {ChatConversation.SportName(sport).ToLowerInvariant()} {EnvironmentName(preferred[0])} trên Sun Sport.");

        return new WeatherAdvice(date, hour, condition, forecast, outOfRange, preferred, suggestions, string.Join(" ", lines));
    }

    private static int Rank(IReadOnlyList<string> preferred, string environment)
    {
        var i = preferred.ToList().IndexOf(environment);
        return i < 0 ? int.MaxValue : i;
    }

    private static string Describe(HourlyForecast f)
    {
        var parts = new List<string>();
        if (f.RainProb is double r) parts.Add($"khả năng mưa {r:0}%");
        if (f.TempC is double t) parts.Add($"{t:0}°C");
        if (f.WindKmh is double w) parts.Add($"gió {w:0} km/h");
        if (f.UvIndex is double u && u >= 3) parts.Add($"UV {u:0}");
        return parts.Count == 0 ? "không đủ số liệu" : string.Join(", ", parts);
    }
}
