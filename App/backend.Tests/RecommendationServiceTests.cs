using System.Text.Json;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Luồng gợi ý từ đầu đến cuối với dữ liệu giả lập (không DB, không gọi Gemini/Open-Meteo thật).</summary>
public sealed class RecommendationServiceTests
{
    // 2026-11-30 10:00 giờ Việt Nam (thứ hai).
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 30);
    private static readonly DateOnly Tomorrow = Today.AddDays(1);

    [Fact]
    public async Task Form_request_filters_window_radius_busy_unpriced_and_ranks_with_weather()
    {
        var h = new Harness();
        h.Busy.Add(new BusyInterval(11, Slot(Tomorrow, 19), Slot(Tomorrow, 20)));        // A sân 11 kín 19h.
        h.Weather[(1, Slot(Tomorrow, 19))] = new HourlyForecast(70, 26, 10, 0);
        h.Weather[(2, Slot(Tomorrow, 19))] = new HourlyForecast(70, 26, 10, 0);
        var result = await h.Service.RecommendAsync(4, Form("tennis", Tomorrow, "19:00"), CancellationToken.None);

        Assert.Equal("form", result.Parsed.ParsedBy);
        Assert.All(result.Items, i => Assert.InRange(i.StartHour, 17, 21));
        Assert.DoesNotContain(result.Items, i => i.VenueName == "Xa");                // 30 km > bán kính 5 km.
        Assert.DoesNotContain(result.Items, i => i.CourtId == "11" && i.StartHour == 19); // Đang bận.
        Assert.DoesNotContain(result.Items, i => i.StartHour == 21 && i.VenueId == "1");  // A chưa có giá sau 21h.
        Assert.Equal("2", result.Items[0].VenueId);                                     // Có mái che thắng khi mưa 70%.
        Assert.Equal("rain", result.Items[0].Weather.Condition);
        Assert.True(result.WeatherAvailable);
        Assert.Equal(5, result.Items.Count);
        Assert.Equal("77", result.SuggestionLogId);
        using var shown = JsonDocument.Parse(h.LoggedItems!);
        Assert.Equal(5, shown.RootElement.GetArrayLength());
        Assert.Equal(2, shown.RootElement[0].GetProperty("venue_id").GetInt64());
        Assert.Contains("\"location_source\":\"profile\"", h.LoggedQuery);
    }

    [Fact]
    public async Task Habit_counts_feed_the_h_component()
    {
        var h = new Harness();
        h.Habits[11] = 3;
        var result = await h.Service.RecommendAsync(4, Form("tennis", Tomorrow, "18:00"), CancellationToken.None);
        Assert.Equal(1, result.Items.First(i => i.CourtId == "11").Breakdown.H);
    }

    [Fact]
    public async Task Text_without_llm_uses_keyword_parser()
    {
        var h = new Harness();
        var result = await h.Service.RecommendAsync(4, new RecommendationRequest { Text = "mai 7 giờ tối đánh tennis" }, CancellationToken.None);
        Assert.Equal("keywords", result.Parsed.ParsedBy);
        Assert.Equal(("tennis", Tomorrow, "19:00"), (result.Parsed.Sport, result.Parsed.Date, result.Parsed.Time));
        Assert.Null(result.Note);
    }

    [Fact]
    public async Task Text_uses_gemini_when_configured_and_falls_back_when_it_fails()
    {
        var h = new Harness { Llm = new FakeLlm(new ParsedQuery("badminton", Tomorrow, 18, 3)) };
        var ok = await h.Service.RecommendAsync(4, new RecommendationRequest { Text = "cầu lông tối mai" }, CancellationToken.None);
        Assert.Equal(("gemini", "badminton", 3.0), (ok.Parsed.ParsedBy, ok.Parsed.Sport, ok.Parsed.RadiusKm));

        var failing = new Harness { Llm = new FakeLlm(null) };
        var fallback = await failing.Service.RecommendAsync(4, new RecommendationRequest { Text = "mai 18h tennis" }, CancellationToken.None);
        Assert.Equal("keywords", fallback.Parsed.ParsedBy);
        Assert.Contains("từ khóa", fallback.Note);
    }

    [Fact]
    public async Task Text_without_sport_returns_422_with_what_was_understood()
    {
        var error = await Assert.ThrowsAsync<NeedMoreInfoException>(() =>
            new Harness().Service.RecommendAsync(4, new RecommendationRequest { Text = "mai 7 giờ tối gần nhà" }, CancellationToken.None));
        Assert.Null(error.Parsed.Sport);
        Assert.Equal(Tomorrow, error.Parsed.Date);
        Assert.Equal("19:00", error.Parsed.Time);
    }

    [Fact]
    public async Task Missing_location_is_reported()
    {
        var h = new Harness();
        h.User.Lat = null;
        h.User.Lng = null;
        var error = await Assert.ThrowsAsync<ApiException>(() => h.Service.RecommendAsync(4, Form("tennis", Tomorrow, "19:00"), CancellationToken.None));
        Assert.Equal("LOCATION_REQUIRED", error.Code);

        // Có tọa độ thiết bị thì không cần vị trí trong hồ sơ.
        var result = await h.Service.RecommendAsync(4, new RecommendationRequest { Sport = "tennis", Date = Tomorrow, Time = "19:00", Lat = 21.04, Lng = 105.80 }, CancellationToken.None);
        Assert.Equal("device", result.Location.Source);
    }

    [Theory]
    [InlineData("golf", null, null, "INVALID_SPORT")]
    [InlineData("tennis", "7 giờ", null, "INVALID_TIME")]
    [InlineData("tennis", "19:00", 80.0, "INVALID_RADIUS")]
    [InlineData("tennis", "08:00", null, "SLOT_IN_PAST")]   // Hôm nay 8h đã qua (bây giờ 10h).
    public async Task Invalid_form_values_are_rejected(string sport, string? time, double? radius, string code)
    {
        var request = new RecommendationRequest { Sport = sport, Date = Today, Time = time, RadiusKm = radius };
        var error = await Assert.ThrowsAsync<ApiException>(() => new Harness().Service.RecommendAsync(4, request, CancellationToken.None));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task No_free_slot_gives_empty_list_and_still_logs()
    {
        var h = new Harness();
        var result = await h.Service.RecommendAsync(4, Form("table_tennis", Tomorrow, "19:00"), CancellationToken.None);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.CandidateCount);
        Assert.Equal("[]", h.LoggedItems);
    }

    [Fact]
    public void Missing_time_defaults_to_next_hour_today_or_18h_another_day()
    {
        var local = Now.ToOffset(TimeSpan.FromHours(7));
        Assert.Equal((Today, 11), RecommendationService.ResolveSlot(new ParsedQuery("tennis", null, null, null), Today, local, Now));
        Assert.Equal((Tomorrow, 18), RecommendationService.ResolveSlot(new ParsedQuery("tennis", Tomorrow, null, null), Today, local, Now));
        Assert.Equal((Tomorrow, 9), RecommendationService.ResolveSlot(new ParsedQuery("tennis", null, 9, null), Today, local, Now)); // 9h hôm nay đã qua.
    }

    private static RecommendationRequest Form(string sport, DateOnly date, string time) => new() { Sport = sport, Date = date, Time = time };
    private static DateTimeOffset Slot(DateOnly d, int h) => new(d.ToDateTime(new TimeOnly(h, 0)), TimeSpan.FromHours(7));

    private sealed class Harness
    {
        public User User { get; } = new() { Id = 4, Name = "An", Email = "an@datsan.vn", Role = "player", Status = "active", Lat = 21.0362, Lng = 105.7906 };
        public List<BusyInterval> Busy { get; } = [];
        public Dictionary<long, int> Habits { get; } = [];
        public Dictionary<(long, DateTimeOffset), HourlyForecast> Weather { get; } = [];
        public IQueryTextParser Llm { get; init; } = new FakeLlm(null, configured: false);
        public string? LoggedQuery { get; private set; }
        public string? LoggedItems { get; private set; }

        public RecommendationService Service => new(new Users(User), new Venues(), new Data(this), new Settings(),
            new FakeWeather(Weather), Llm, new FixedClock(Now), NullLogger<RecommendationService>.Instance);

        private sealed class Data(Harness h) : IRecommendationRepository
        {
            public Task<IReadOnlyList<BusyInterval>> GetBusyIntervalsAsync(DateTimeOffset f, DateTimeOffset t, DateTimeOffset n, CancellationToken c) =>
                Task.FromResult<IReadOnlyList<BusyInterval>>(h.Busy);
            public Task<IReadOnlyDictionary<long, int>> GetHabitCountsAsync(long u, CancellationToken c) =>
                Task.FromResult<IReadOnlyDictionary<long, int>>(h.Habits);
            public Task<IReadOnlyList<CachedForecast>> GetForecastsAsync(IReadOnlyCollection<long> v, DateTimeOffset f, DateTimeOffset t, CancellationToken c) =>
                Task.FromResult<IReadOnlyList<CachedForecast>>([]);
            public Task SaveForecastsAsync(long v, IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)> r, DateTimeOffset f, CancellationToken c) => Task.CompletedTask;
            public Task<long> AddLogAsync(long u, string q, string items, CancellationToken c)
            {
                h.LoggedQuery = q;
                h.LoggedItems = items;
                return Task.FromResult(77L);
            }
        }
    }

    private sealed class Venues : IVenueRepository
    {
        // A: tennis ngoài trời 1,2 km (2 sân, có giá 6–21h); B: tennis có mái 2,5 km; Xa: 30 km.
        private static VenueSummary V(long id, string name, double lat, double lng) =>
            new(id, name, "Hà Nội", lat, lng, new TimeOnly(6, 0), new TimeOnly(23, 0), "[]", "[]", ["tennis"], [], 100_000, false);

        public Task<IReadOnlyList<VenueSummary>> GetApprovedSummariesAsync(DateTimeOffset now, CancellationToken c) =>
            Task.FromResult<IReadOnlyList<VenueSummary>>([V(1, "A", 21.0450, 105.7980), V(2, "B", 21.0340, 105.8150), V(3, "Xa", 21.30, 105.79)]);

        public Task<IReadOnlyList<CourtInfo>> GetActiveCourtsAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<CourtInfo>>(
        [
            new(11, 1, "tennis", "Tennis 1", "outdoor"), new(12, 1, "tennis", "Tennis 2", "outdoor"),
            new(21, 2, "tennis", "Tennis mái 1", "covered"), new(31, 3, "tennis", "Tennis xa", "indoor"),
        ]);

        public Task<IReadOnlyList<PriceRuleInfo>> GetPriceRulesAsync(CancellationToken c) =>
            Task.FromResult<IReadOnlyList<PriceRuleInfo>>(Enumerable.Range(0, 7).SelectMany(d => new[]
            {
                new PriceRuleInfo(1, "tennis", (short)d, 6, 21, 150_000),
                new PriceRuleInfo(2, "tennis", (short)d, 6, 23, 200_000),
                new PriceRuleInfo(3, "tennis", (short)d, 6, 23, 100_000),
            }).ToList());
    }

    private sealed class Users(User user) : IUserRepository
    {
        public Task<User?> FindByEmailAsync(string email, CancellationToken c) => Task.FromResult<User?>(user);
        public Task<User?> FindByIdAsync(long id, CancellationToken c) => Task.FromResult<User?>(user);
        public Task<bool> EmailExistsAsync(string email, CancellationToken c) => Task.FromResult(false);
        public Task<bool> PhoneExistsAsync(string phone, CancellationToken c) => Task.FromResult(false);
        public Task AddAsync(User u, CancellationToken c) => Task.CompletedTask;
    }

    private sealed class Settings : ISettingRepository
    {
        public Task<string?> GetValueAsync(string key, CancellationToken c) => Task.FromResult<string?>(key switch
        {
            "default_radius_km" => "5", "time_window_hours" => "2", "top_k" => "5", _ => null,
        });
    }

    private sealed class FakeWeather(Dictionary<(long, DateTimeOffset), HourlyForecast> data) : IWeatherForecastService
    {
        public Task<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>> GetAsync(
            IReadOnlyList<VenuePoint> venues, IReadOnlyCollection<DateTimeOffset> hours, CancellationToken c) =>
            Task.FromResult<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>>(
                data.ToDictionary(kv => (kv.Key.Item1, kv.Key.Item2), kv => kv.Value));
    }

    private sealed class FakeLlm(ParsedQuery? answer, bool configured = true) : IQueryTextParser
    {
        public bool IsConfigured => configured;
        public Task<ParsedQuery> ParseAsync(string text, DateTimeOffset localNow, CancellationToken c) =>
            answer is null ? throw new QueryParseException("Đã hết lượt gọi Gemini miễn phí trong lúc này.") : Task.FromResult(answer);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
