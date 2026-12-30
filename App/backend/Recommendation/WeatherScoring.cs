namespace DatSan.Api.Recommendation;

/// <summary>Dự báo của một giờ tại một cụm sân (từ weather_cache / Open-Meteo). Trường nào thiếu thì null.</summary>
public sealed record HourlyForecast(double? RainProb, double? TempC, double? WindKmh, double? UvIndex);

public enum WeatherCondition { Unknown, Rain, Hot, Windy, Nice }

public static class WeatherScoring
{
    /// <summary>Điểm W theo bảng trong tài liệu (mục 7.5): gặp điều kiện đầu tiên thì dừng.</summary>
    public static (double Score, WeatherCondition Condition) Score(HourlyForecast? forecast, bool sheltered, WeatherRules rules)
    {
        if (forecast is null || forecast is { RainProb: null, TempC: null, WindKmh: null, UvIndex: null })
            return (WeatherRules.UnknownScore, WeatherCondition.Unknown);

        var (condition, score) =
            forecast.RainProb >= rules.RainProbThreshold ? (WeatherCondition.Rain, rules.Rain)
            : forecast.TempC >= rules.HotTempC || forecast.UvIndex >= rules.UvIndexThreshold ? (WeatherCondition.Hot, rules.Hot)
            : forecast.WindKmh >= rules.WindKmhThreshold ? (WeatherCondition.Windy, rules.Windy)
            : (WeatherCondition.Nice, rules.Nice);
        return (sheltered ? score.Sheltered : score.Outdoor, condition);
    }
}
