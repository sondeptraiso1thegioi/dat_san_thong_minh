using System.Text.Json;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Hiểu câu (từ khóa, đọc trả lời Gemini), đọc Open-Meteo và cache thời tiết — không gọi mạng thật.</summary>
public sealed class RecommendationParsingTests
{
    // Thứ hai 30/11/2026, 10:00 giờ Việt Nam.
    private static readonly DateTimeOffset LocalNow = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly DateOnly Today = new(2026, 11, 30);

    [Theory]
    [InlineData("tối thứ bảy 7 giờ đánh tennis gần nhà", "tennis", "2026-12-05", 19, null)]
    [InlineData("mai 18h chơi cầu lông bán kính 3 km", "badminton", "2026-12-01", 18, 3.0)]
    [InlineData("Tôi muốn đánh bóng bàn 7h sáng ngày kia", "table_tennis", "2026-12-02", 7, null)]
    [InlineData("pickleball chiều nay 3 giờ", "pickleball", "2026-11-30", 15, null)]
    [InlineData("toi nay 8h danh cau long", "badminton", "2026-11-30", 20, null)]
    [InlineData("tôi muốn chơi tennis 7h", "tennis", null, 7, null)]          // "tôi" không phải "tối".
    [InlineData("table tennis 20/12 lúc 18:30", "table_tennis", "2026-12-20", 18, null)]
    [InlineData("chủ nhật quần vợt 6h, 2,5 km", "tennis", "2026-12-06", 6, 2.5)]
    [InlineData("hôm nay đi chơi", null, "2026-11-30", null, null)]
    [InlineData("đánh cầu lông tối nay", "badminton", "2026-11-30", 19, null)]   // Chỉ nói buổi, không nói giờ.
    [InlineData("chiều mai pickleball", "pickleball", "2026-12-01", 16, null)]
    [InlineData("sáng thứ bảy tennis", "tennis", "2026-12-05", 7, null)]
    [InlineData("tôi muốn đánh tennis", "tennis", null, null, null)]               // "tôi" không phải buổi tối.
    public void Keyword_parser_understands_common_vietnamese_phrases(string text, string? sport, string? date, int? hour, double? radius)
    {
        var parsed = KeywordQueryParser.Parse(text, LocalNow);
        Assert.Equal(sport, parsed.Sport);
        Assert.Equal(date is null ? null : DateOnly.Parse(date), parsed.Date);
        Assert.Equal(hour, parsed.Hour);
        Assert.Equal(radius, parsed.RadiusKm);
    }

    [Fact]
    public void Gemini_answer_is_read_from_candidates_and_validated()
    {
        var body = Envelope("""{"sport":"badminton","date":"2026-12-05","time":"19:00","radius_km":4}""");
        Assert.Equal(new ParsedQuery("badminton", new DateOnly(2026, 12, 5), 19, 4), GeminiQueryParser.ReadAnswer(body, Today));

        // Giá trị lạ từ mô hình bị bỏ, không tin đầu ra của LLM.
        var odd = Envelope("""{"sport":"golf","date":"2020-01-01","time":"25:00","radius_km":500}""");
        Assert.Equal(new ParsedQuery(null, null, null, null), GeminiQueryParser.ReadAnswer(odd, Today));

        var fenced = Envelope("```json\n{\"sport\":\"tennis\",\"date\":null,\"time\":\"07:00\",\"radius_km\":null}\n```");
        Assert.Equal(new ParsedQuery("tennis", null, 7, null), GeminiQueryParser.ReadAnswer(fenced, Today));
    }

    [Fact]
    public void Gemini_garbage_raises_parse_exception()
    {
        Assert.Throws<QueryParseException>(() => GeminiQueryParser.ReadAnswer("{}", Today));
        Assert.Throws<QueryParseException>(() => GeminiQueryParser.ReadAnswer(Envelope("xin chào"), Today));
    }

    [Fact]
    public void Gemini_prompt_carries_today_and_the_user_text()
    {
        var prompt = GeminiQueryParser.BuildPrompt("tối mai \"đánh\" tennis", LocalNow);
        Assert.Contains("2026-11-30 (thứ hai)", prompt);
        Assert.Contains("10:00", prompt);
        Assert.Contains("tối mai 'đánh' tennis", prompt);
    }

    [Fact]
    public void Open_meteo_hourly_block_is_parsed_with_vietnam_offset_and_nulls()
    {
        using var doc = JsonDocument.Parse("""
            {"hourly":{"time":["2026-11-30T19:00","2026-11-30T20:00"],
             "precipitation_probability":[70,null],"temperature_2m":[26.4,25.9],"wind_speed_10m":[12.0,8.5],"uv_index":[0,0]}}
            """);
        var rows = OpenMeteoClient.Parse(doc.RootElement)!;
        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 19, 0, 0, TimeSpan.FromHours(7)), rows[0].Hour);
        Assert.Equal(new HourlyForecast(70, 26.4, 12.0, 0), rows[0].Forecast);
        Assert.Null(rows[1].Forecast.RainProb);
        Assert.Null(OpenMeteoClient.Parse(JsonDocument.Parse("""{"error":true}""").RootElement));
    }

    [Fact]
    public void Open_meteo_url_uses_documented_parameters()
    {
        Assert.Equal("/v1/forecast?latitude=21.07&longitude=105.82&hourly=precipitation_probability,temperature_2m,wind_speed_10m,uv_index&timezone=Asia%2FHo_Chi_Minh&forecast_days=7",
            OpenMeteoClient.BuildPath(21.07, 105.82));
    }

    [Fact]
    public async Task Weather_cache_is_used_when_fresh_and_refreshed_when_older_than_one_hour()
    {
        var now = LocalNow.ToUniversalTime();
        var h19 = new DateTimeOffset(2026, 11, 30, 19, 0, 0, TimeSpan.FromHours(7));
        var repo = new CacheRepo();
        repo.Rows.Add(new CachedForecast(1, h19, new HourlyForecast(10, 28, 5, 2), now.AddMinutes(-20))); // Còn mới.
        repo.Rows.Add(new CachedForecast(2, h19, new HourlyForecast(10, 28, 5, 2), now.AddHours(-2)));    // Đã cũ.
        var provider = new FakeProvider([(h19, new HourlyForecast(80, 25, 9, 0))]);
        var service = new WeatherForecastService(repo, provider, new FixedClock(now), NullLogger<WeatherForecastService>.Instance);

        var result = await service.GetAsync([new VenuePoint(1, 21, 105), new VenuePoint(2, 21.1, 105.1)], [h19], CancellationToken.None);

        Assert.Equal(10, result[(1, h19)].RainProb);   // Lấy từ cache.
        Assert.Equal(80, result[(2, h19)].RainProb);   // Gọi lại vì cache cũ hơn 1 giờ.
        Assert.Equal(1, provider.Calls);
        Assert.Equal([2L], repo.SavedVenues);
    }

    [Fact]
    public async Task Weather_failure_or_hours_beyond_seven_days_give_no_forecast()
    {
        var now = LocalNow.ToUniversalTime();
        var later = new DateTimeOffset(2026, 12, 10, 19, 0, 0, TimeSpan.FromHours(7)); // Ngoài 7 ngày.
        var h19 = new DateTimeOffset(2026, 11, 30, 19, 0, 0, TimeSpan.FromHours(7));
        var provider = new FakeProvider(null);
        var service = new WeatherForecastService(new CacheRepo(), provider, new FixedClock(now), NullLogger<WeatherForecastService>.Instance);

        Assert.Empty(await service.GetAsync([new VenuePoint(1, 21, 105)], [later], CancellationToken.None));
        Assert.Equal(0, provider.Calls);
        Assert.Empty(await service.GetAsync([new VenuePoint(1, 21, 105)], [h19], CancellationToken.None));
        Assert.Equal(1, provider.Calls);
    }

    private static string Envelope(string answer) =>
        JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = answer } } } } } });

    private sealed class CacheRepo : IRecommendationRepository
    {
        public List<CachedForecast> Rows { get; } = [];
        public List<long> SavedVenues { get; } = [];
        public Task<IReadOnlyList<BusyInterval>> GetBusyIntervalsAsync(DateTimeOffset f, DateTimeOffset t, DateTimeOffset n, CancellationToken c) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<long, int>> GetHabitCountsAsync(long u, CancellationToken c) => throw new NotSupportedException();
        public Task<IReadOnlyList<CachedForecast>> GetForecastsAsync(IReadOnlyCollection<long> v, DateTimeOffset f, DateTimeOffset t, CancellationToken c) =>
            Task.FromResult<IReadOnlyList<CachedForecast>>(Rows.Where(r => v.Contains(r.VenueId) && r.Hour >= f && r.Hour <= t).ToList());
        public Task SaveForecastsAsync(long v, IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)> r, DateTimeOffset f, CancellationToken c)
        {
            SavedVenues.Add(v);
            return Task.CompletedTask;
        }
        public Task<long> AddLogAsync(long u, string q, string i, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class FakeProvider(IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)>? rows) : IWeatherProvider
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)>?> GetHourlyAsync(double lat, double lng, CancellationToken c)
        {
            Calls++;
            return Task.FromResult(rows);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
