using DatSan.Api.Recommendation;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Test bắt buộc của mục 7 tài liệu: hàm chấm điểm C# thuần, không gọi DB.</summary>
public sealed class RecommendationScoringTests
{
    private static readonly DateOnly Day = new(2026, 11, 7);
    private static readonly HourlyForecast Rain70 = new(70, 26, 10, 0);
    private static readonly HourlyForecast Nice28 = new(10, 28, 8, 3);

    private static ScoringContext Context(int desiredHour) =>
        new(desiredHour, RadiusKm: 5, TimeWindowHours: 2, TopK: 5, ScoreWeights.Default, WeatherRules.Default);

    // Ca 1 và 1b: tennis 19:00, bán kính 5 km.
    private static List<Candidate> Case1(HourlyForecast forecast) =>
    [
        Court(1, "A", "outdoor", 19, 1.2, 150_000, habit: 3, forecast: forecast), // H = 1: đã đặt sân này ≥ 3 lần.
        Court(2, "B", "covered", 19, 2.5, 200_000, habit: 0, forecast: forecast),
        Court(3, "C", "indoor", 19, 4.0, 300_000, habit: 0, forecast: forecast, vip: true),
    ];

    [Fact]
    public void Case1_rain_70_percent_prefers_covered_court_and_keeps_vip_order()
    {
        var ranked = ScoringEngine.Rank(Case1(Rain70), Context(19));

        Assert.Equal(["B", "A", "C"], ranked.Select(x => x.Candidate.VenueName));
        Assert.Equal(0.58, Math.Round(ranked[0].Score, 2));
        Assert.Equal(0.53, Math.Round(ranked[1].Score, 2));
        Assert.Equal(0.46, Math.Round(ranked[2].Score, 2));
        Assert.True(ranked[2].Candidate.IsVip);              // C là VIP nhưng vẫn đứng cuối.
        Assert.Equal(new ScoreBreakdown(0.5, 1, 1, 0, 200_000 / 300_000.0), ranked[0].Breakdown);
        Assert.Equal(0.0, ranked[1].Breakdown.W);              // A ngoài trời gặp mưa: W = 0 kèm cảnh báo.
        Assert.Equal("Sân ngoài trời, có thể mưa (70%)", ranked[1].Warning);
        Assert.StartsWith("Có mái che, dự báo mưa 70% lúc 19:00", ranked[0].Reason);
    }

    [Fact]
    public void Case1b_nice_weather_prefers_nearest_outdoor_court()
    {
        var ranked = ScoringEngine.Rank(Case1(Nice28), Context(19));

        Assert.Equal(["A", "B", "C"], ranked.Select(x => x.Candidate.VenueName));
        Assert.Equal(0.78, Math.Round(ranked[0].Score, 2));
        Assert.Equal(0.48, Math.Round(ranked[1].Score, 2));
        Assert.Equal(0.36, Math.Round(ranked[2].Score, 2));
        Assert.Null(ranked[0].Warning);
    }

    [Fact]
    public void Case2_badminton_18h_suggests_nearby_court_at_neighbour_hours_before_far_court()
    {
        // X kín lúc 18:00 nên chỉ có ứng viên 17:00 và 19:00; Y trống 18:00; cùng giá 120k, trời đẹp.
        List<Candidate> candidates =
        [
            Court(10, "X", "indoor", 19, 1.0, 120_000, habit: 3, forecast: Nice28, sport: "badminton"),
            Court(20, "Y", "indoor", 18, 3.0, 120_000, habit: 0, forecast: Nice28, sport: "badminton"),
            Court(10, "X", "indoor", 17, 1.0, 120_000, habit: 3, forecast: Nice28, sport: "badminton"),
        ];
        var ranked = ScoringEngine.Rank(candidates, Context(18));

        Assert.Equal(["X 17", "X 19", "Y 18"], ranked.Select(x => $"{x.Candidate.VenueName} {x.Candidate.Hour}"));
        Assert.Equal(0.515, Math.Round(ranked[0].Score, 3));
        Assert.Equal(0.515, Math.Round(ranked[1].Score, 3));   // Bằng điểm: giờ sớm hơn đứng trước.
        Assert.Equal(0.42, Math.Round(ranked[2].Score, 3));
        Assert.Equal(0.5, ranked[0].Breakdown.T);
    }

    [Theory]
    [InlineData(70, 26, 10, 0, true, 1.0, WeatherCondition.Rain)]
    [InlineData(70, 26, 10, 0, false, 0.0, WeatherCondition.Rain)]
    [InlineData(50, 26, 10, 0, false, 0.0, WeatherCondition.Rain)]     // Ngưỡng ≥ 50%.
    [InlineData(20, 36, 10, 0, false, 0.3, WeatherCondition.Hot)]
    [InlineData(20, 30, 10, 9, true, 0.8, WeatherCondition.Hot)]       // UV ≥ 8.
    [InlineData(20, 30, 31, 2, false, 0.3, WeatherCondition.Windy)]
    [InlineData(20, 28, 10, 2, true, 0.6, WeatherCondition.Nice)]
    [InlineData(20, 28, 10, 2, false, 1.0, WeatherCondition.Nice)]
    public void Weather_table_is_checked_in_order(double rain, double temp, double wind, double uv, bool sheltered,
        double expected, WeatherCondition condition)
    {
        var (score, actual) = WeatherScoring.Score(new HourlyForecast(rain, temp, wind, uv), sheltered, WeatherRules.Default);
        Assert.Equal(expected, score);
        Assert.Equal(condition, actual);
    }

    [Fact]
    public void Missing_forecast_scores_half_for_every_court()
    {
        Assert.Equal((0.5, WeatherCondition.Unknown), WeatherScoring.Score(null, true, WeatherRules.Default));
        Assert.Equal((0.5, WeatherCondition.Unknown), WeatherScoring.Score(new HourlyForecast(null, null, null, null), false, WeatherRules.Default));
    }

    [Fact]
    public void Habit_is_capped_at_three_bookings_and_distance_beyond_radius_scores_zero()
    {
        var context = Context(19);
        var regular = ScoringEngine.Score(Court(1, "A", "indoor", 19, 6, 100, habit: 7, forecast: null), context, 100);
        Assert.Equal(1, regular.Breakdown.H);
        Assert.Equal(0, regular.Breakdown.G);
        var once = ScoringEngine.Score(Court(1, "A", "indoor", 19, 1, 100, habit: 1, forecast: null), context, 100);
        Assert.Equal(1 / 3.0, once.Breakdown.H);
    }

    [Fact]
    public void Top_k_limits_results()
    {
        var many = Enumerable.Range(0, 9).Select(i => Court(i, $"V{i}", "indoor", 19, i * 0.5, 100_000, 0, Nice28)).ToList();
        Assert.Equal(5, ScoringEngine.Rank(many, Context(19)).Count);
        Assert.Empty(ScoringEngine.Rank([], Context(19)));
    }

    [Fact]
    public void Reasons_mention_habit_distance_and_time_shift()
    {
        var context = Context(19);
        var habit = ScoringEngine.Score(Court(1, "A", "indoor", 19, 4.5, 100, habit: 3, forecast: null), context, 100);
        Assert.Equal("Đúng giờ bạn muốn, sân bạn hay đặt", habit.Reason);
        var near = ScoringEngine.Score(Court(1, "A", "indoor", 18, 0.3, 100, habit: 0, forecast: null), context, 100);
        Assert.Equal("Cách 0,3 km, sớm hơn 1 giờ so với giờ bạn muốn", near.Reason);
    }

    [Fact]
    public void Settings_fall_back_per_key_when_json_is_missing_or_invalid()
    {
        Assert.Equal(ScoreWeights.Default, ScoreWeights.Parse(null));
        Assert.Equal(ScoreWeights.Default, ScoreWeights.Parse("not json"));
        var custom = ScoreWeights.Parse("""{"distance":0.5,"time":"x","weather":2}""");
        Assert.Equal(new ScoreWeights(0.5, 0.25, 0.25, 0.10, 0.10), custom);

        var rules = WeatherRules.Parse("""{"rain_prob_threshold":60,"score":{"rain":{"sheltered":0.9,"outdoor":0.1}}}""");
        Assert.Equal(60, rules.RainProbThreshold);
        Assert.Equal(new WeatherScore(0.9, 0.1), rules.Rain);
        Assert.Equal(WeatherRules.Default.Nice, rules.Nice);

        Assert.Equal(2, SettingJson.Int("2", 1, 0, 6));
        Assert.Equal(1, SettingJson.Int("99", 1, 0, 6));
        Assert.Equal(5, SettingJson.Int("\"5\"", 3, 1, 20));
    }

    [Fact]
    public void Seeded_settings_from_sql_parse_to_the_documented_defaults()
    {
        var weights = ScoreWeights.Parse("""{"distance":0.30,"time":0.25,"weather":0.25,"habit":0.10,"price":0.10}""");
        Assert.Equal(ScoreWeights.Default, weights);
        var rules = WeatherRules.Parse("""
            {"rain_prob_threshold":50,"hot_temp_c":35,"uv_index_threshold":8,"wind_kmh_threshold":30,
             "nice_temp_min":20,"nice_temp_max":32,"score":{"rain":{"sheltered":1.0,"outdoor":0.0},
             "hot":{"sheltered":0.8,"outdoor":0.3},"windy":{"sheltered":0.8,"outdoor":0.3},
             "nice":{"sheltered":0.6,"outdoor":1.0}}}
            """);
        Assert.Equal(WeatherRules.Default, rules);
    }

    private static Candidate Court(long courtId, string venue, string environment, int hour, double km, long price,
        int habit, HourlyForecast? forecast, bool vip = false, string sport = "tennis") =>
        new(courtId, courtId, venue, "Hà Nội", 21.03, 105.8, $"Sân {courtId}", sport, environment,
            new DateTimeOffset(Day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(7)), hour, km, price, vip, habit, forecast);
}
