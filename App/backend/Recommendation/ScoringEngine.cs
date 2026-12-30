namespace DatSan.Api.Recommendation;

/// <summary>Một cặp (sân con, khung 1 giờ) còn trống, đã có giá; đầu vào của bước chấm điểm.</summary>
public sealed record Candidate(
    long CourtId, long VenueId, string VenueName, string VenueAddress, double VenueLat, double VenueLng,
    string CourtName, string Sport, string Environment, DateTimeOffset StartAt, int Hour,
    double DistanceKm, long Price, bool IsVip, int HabitCount, HourlyForecast? Forecast)
{
    public bool Sheltered => Environment is "indoor" or "covered";
}

/// <summary>Các thành phần điểm, mỗi thành phần trong khoảng 0–1.</summary>
public sealed record ScoreBreakdown(double G, double T, double W, double H, double P);

public sealed record ScoredCandidate(
    Candidate Candidate, double Score, ScoreBreakdown Breakdown, WeatherCondition Weather, string Reason, string? Warning);

/// <summary>Tham số của một lượt gợi ý: giờ muốn chơi, bán kính, khoảng giờ quanh giờ muốn, số kết quả.</summary>
public sealed record ScoringContext(int DesiredHour, double RadiusKm, int TimeWindowHours, int TopK, ScoreWeights Weights, WeatherRules Rules);

/// <summary>
/// Chấm điểm gợi ý sân (mục 7 tài liệu), hàm thuần không gọi DB hay mạng để kiểm thử và trình bày:
/// score = wG·G + wT·T + wW·W + wH·H − wP·P.
/// </summary>
public static class ScoringEngine
{
    public const int HabitCap = 3;

    public static IReadOnlyList<ScoredCandidate> Rank(IReadOnlyList<Candidate> candidates, ScoringContext context)
    {
        if (candidates.Count == 0) return [];
        var maxPrice = candidates.Max(c => c.Price);
        return candidates
            .Select(c => Score(c, context, maxPrice))
            // Giảm dần theo điểm; bằng điểm thì giờ sớm hơn trước, rồi gần hơn. VIP không đổi thứ tự.
            .OrderByDescending(x => Math.Round(x.Score, 9))
            .ThenBy(x => x.Candidate.StartAt)
            .ThenBy(x => x.Candidate.DistanceKm)
            .ThenBy(x => x.Candidate.CourtId)
            .Take(context.TopK)
            .ToList();
    }

    public static ScoredCandidate Score(Candidate c, ScoringContext context, long maxPrice)
    {
        var g = Clamp01(1 - c.DistanceKm / context.RadiusKm);
        var t = context.TimeWindowHours <= 0
            ? (c.Hour == context.DesiredHour ? 1 : 0)
            : Clamp01(1 - Math.Abs(c.Hour - context.DesiredHour) / (double)context.TimeWindowHours);
        var (w, weather) = WeatherScoring.Score(c.Forecast, c.Sheltered, context.Rules);
        var h = Math.Min(c.HabitCount, HabitCap) / (double)HabitCap;
        var p = maxPrice > 0 ? Clamp01(c.Price / (double)maxPrice) : 0;
        var weights = context.Weights;
        var score = weights.Distance * g + weights.Time * t + weights.Weather * w + weights.Habit * h - weights.Price * p;
        var breakdown = new ScoreBreakdown(g, t, w, h, p);
        var (reason, warning) = ReasonBuilder.Build(c, breakdown, weather, context);
        return new ScoredCandidate(c, score, breakdown, weather, reason, warning);
    }

    private static double Clamp01(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
}
