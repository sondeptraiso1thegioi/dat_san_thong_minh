using DatSan.Api.Config;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.ZaloChat;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>OA giả lập: gộp tin nhắn, hỏi tiếp phần thiếu, tạo link Mini App có ?ctx= và đọc lại ngữ cảnh — không gọi mạng.</summary>
public sealed class ZaloChatTests
{
    // Thứ hai 30/11/2026, 10:00 giờ Việt Nam.
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 0, 0, TimeSpan.Zero);
    private const string DevLink = "https://zalo.me/s/4340742367833215183/?env=DEVELOPMENT&version=zdev-628e9a56";

    [Fact]
    public async Task Messages_are_merged_until_enough_to_send_a_mini_app_link()
    {
        var (service, store) = Create(DevLink);

        var first = await service.HandleTextAsync("u1", "chào shop", default);
        Assert.Equal(ChatStep.Greeting, first.Step);
        Assert.Null(first.LaunchUrl);

        var second = await service.HandleTextAsync("u1", "mình muốn đánh cầu lông", default);
        Assert.Equal(ChatStep.AskTime, second.Step);
        Assert.Contains("cầu lông", second.Text);

        var third = await service.HandleTextAsync("u1", "tối mai 8h nhé", default);
        Assert.Equal(ChatStep.Ready, third.Step);
        Assert.Equal("badminton", third.State.Sport);
        Assert.Equal(new DateOnly(2026, 12, 1), third.State.Date);
        Assert.Equal(20, third.State.Hour);
        Assert.NotNull(third.Launch);
        Assert.Equal($"{DevLink}&ctx={third.Launch!.Token}", third.LaunchUrl);

        var saved = store.FindLaunch(third.Launch.Token, Now);
        Assert.NotNull(saved);
        Assert.Equal("Cầu lông · thứ ba 01/12 · 20:00", saved!.Summary);
        Assert.Contains("tối mai 8h nhé", saved.Text);
    }

    [Fact]
    public async Task Later_message_changes_only_what_it_mentions()
    {
        var (service, _) = Create(DevLink);
        await service.HandleTextAsync("u1", "tối mai 7 giờ đánh tennis", default);
        var changed = await service.HandleTextAsync("u1", "đổi sang 21h", default);
        Assert.Equal(ChatStep.Ready, changed.Step);
        Assert.Equal("tennis", changed.State.Sport);
        Assert.Equal(new DateOnly(2026, 12, 1), changed.State.Date);
        Assert.Equal(21, changed.State.Hour);
    }

    [Fact]
    public async Task Customers_do_not_share_conversations_and_reset_clears_one()
    {
        var (service, store) = Create(DevLink);
        await service.HandleTextAsync("u1", "cầu lông", default);
        var other = await service.HandleTextAsync("u2", "8h tối", default);
        Assert.Equal(ChatStep.AskSport, other.Step);

        var reset = await service.HandleTextAsync("u1", "Làm lại!", default);
        Assert.Equal(ChatStep.Reset, reset.Step);
        Assert.True(store.GetConversation("u1").IsEmpty);
        var u2 = await service.HandleTextAsync("u2", "bóng bàn", default);
        Assert.Equal(ChatStep.Ready, u2.Step);
        Assert.Equal("table_tennis", u2.State.Sport);
        Assert.Equal(20, u2.State.Hour);
    }

    [Fact]
    public async Task Any_time_answer_is_enough_and_missing_link_config_is_reported()
    {
        var (service, _) = Create("");
        await service.HandleTextAsync("u1", "pickleball", default);
        var reply = await service.HandleTextAsync("u1", "giờ nào cũng được", default);
        Assert.Equal(ChatStep.Ready, reply.Step);
        Assert.True(reply.State.AnyTime);
        Assert.NotNull(reply.Launch);
        Assert.Null(reply.LaunchUrl);
        Assert.Contains("MiniAppLaunchUrl", reply.Text);
    }

    [Theory]
    [InlineData("https://zalo.me/s/123/", "abc123", "https://zalo.me/s/123/?ctx=abc123")]
    [InlineData("https://zalo.me/s/123/?env=DEVELOPMENT&version=zdev-1", "abc123", "https://zalo.me/s/123/?env=DEVELOPMENT&version=zdev-1&ctx=abc123")]
    [InlineData(" https://zalo.me/s/123/? ", "abc123", "https://zalo.me/s/123/?ctx=abc123")]
    [InlineData("", "abc123", null)]
    [InlineData("zalo.me/s/123", "abc123", null)]
    [InlineData("javascript:alert(1)", "abc123", null)]
    public void Launch_url_gets_ctx_parameter(string baseUrl, string token, string? expected) =>
        Assert.Equal(expected, ChatConversation.BuildLaunchUrl(baseUrl, token));

    [Theory]
    [InlineData("làm lại", true)]
    [InlineData("hủy yêu cầu nhé", true)]
    [InlineData("Huy muốn đánh tennis", false)]
    [InlineData("tối mai cầu lông", false)]
    public void Reset_words_are_recognised(string text, bool expected) => Assert.Equal(expected, ChatConversation.IsReset(text));

    [Fact]
    public void Tokens_are_url_safe_and_unknown_tokens_are_not_found()
    {
        var token = MemoryChatContextStore.NewToken();
        Assert.Matches("^[A-Za-z0-9_-]{16}$", token);
        var (_, store) = Create(DevLink);
        Assert.Null(store.FindLaunch(token, Now));
    }

    // ---------------------------------------------------------------- môn không hỗ trợ, thời tiết, PhoBERT

    [Fact]
    public async Task Unsupported_sport_is_declined_but_date_and_time_are_kept()
    {
        var (service, _) = Create(DevLink);
        var reply = await service.HandleTextAsync("u1", "đặt sân bóng đá tối mai 7h", default);
        Assert.Equal(ChatStep.UnsupportedSport, reply.Step);
        Assert.Contains("bóng đá", reply.Text);
        Assert.Contains("4 môn", reply.Text);
        Assert.Null(reply.State.Sport);
        Assert.Equal(new DateOnly(2026, 12, 1), reply.State.Date);
        Assert.Equal(19, reply.State.Hour);
        Assert.Null(reply.LaunchUrl);

        var next = await service.HandleTextAsync("u1", "vậy cầu lông", default);
        Assert.Equal(ChatStep.Ready, next.Step);
        Assert.Equal("badminton", next.State.Sport);
        Assert.Equal(19, next.State.Hour);
    }

    [Fact]
    public async Task Weather_question_gets_advice_and_asks_for_sport_when_missing()
    {
        var weather = new FakeAdvisor();
        var (service, _) = Create(DevLink, weather: weather);
        var reply = await service.HandleTextAsync("u1", "mai có mưa không, nên đánh sân nào", default);
        Assert.Equal(ChatStep.Weather, reply.Step);
        Assert.Equal(ChatIntent.AskWeather, reply.Intent);
        Assert.Null(weather.Sport);
        Assert.Equal(new DateOnly(2026, 12, 1), weather.Date);
        Assert.Null(weather.Hour);
        Assert.StartsWith("TƯ VẤN", reply.Text);
        Assert.Contains("môn gì", reply.Text);
        Assert.Null(reply.LaunchUrl);
    }

    [Fact]
    public async Task Weather_question_with_sport_and_time_also_sends_the_mini_app_link()
    {
        var weather = new FakeAdvisor();
        var (service, _) = Create(DevLink, weather: weather);
        await service.HandleTextAsync("u1", "tennis", default);
        var reply = await service.HandleTextAsync("u1", "thời tiết thứ 7 lúc 17h thế nào", default);
        Assert.Equal(ChatStep.Weather, reply.Step);
        Assert.Equal("tennis", weather.Sport);
        Assert.Equal(new DateOnly(2026, 12, 5), weather.Date);
        Assert.Equal(17, weather.Hour);
        Assert.NotNull(reply.LaunchUrl);
        Assert.Contains("Mở Sun Sport", reply.Text);
    }

    [Fact]
    public async Task PhoBERT_result_is_used_when_configured()
    {
        var nlu = new FakeNlu(new NluResult(ChatIntent.AskWeather, 0.97,
            new ParsedQuery("pickleball", new DateOnly(2026, 12, 2), 18, null), false, null));
        var weather = new FakeAdvisor();
        var (service, _) = Create(DevLink, nlu, weather);
        var reply = await service.HandleTextAsync("u1", "câu gì cũng được vì mô hình giả", default);
        Assert.Equal("phobert", reply.ParsedBy);
        Assert.Equal(ChatStep.Weather, reply.Step);
        Assert.Equal("pickleball", weather.Sport);
        Assert.Equal(new DateOnly(2026, 12, 2), weather.Date);
        Assert.Equal(18, weather.Hour);
        Assert.NotNull(reply.LaunchUrl);
    }

    [Fact]
    public async Task PhoBERT_other_intents_get_their_own_answers()
    {
        var nlu = new FakeNlu(new NluResult(ChatIntent.OutOfScope, 0.9, new ParsedQuery(null, null, null, null), false, null));
        var (service, store) = Create(DevLink, nlu);
        var oos = await service.HandleTextAsync("u1", "kể chuyện cười đi", default);
        Assert.Equal(ChatStep.OutOfScope, oos.Step);
        Assert.True(store.GetConversation("u1").IsEmpty);

        nlu.Next = new NluResult(ChatIntent.CancelBooking, 0.9, new ParsedQuery(null, null, null, null), false, null);
        var cancel = await service.HandleTextAsync("u1", "hủy sân giúp mình", default);
        Assert.Equal(ChatStep.Info, cancel.Step);
        Assert.Contains("Hủy", cancel.Text);

        nlu.Next = new NluResult(ChatIntent.FindCourt, 0.9, new ParsedQuery(null, null, null, null), false, "bóng chuyền");
        var other = await service.HandleTextAsync("u1", "có sân bóng chuyền không", default);
        Assert.Equal(ChatStep.UnsupportedSport, other.Step);
        Assert.Contains("bóng chuyền", other.Text);
    }

    [Fact]
    public async Task Low_confidence_or_failing_PhoBERT_falls_back_to_keywords()
    {
        var nlu = new FakeNlu(new NluResult(ChatIntent.MyBookings, 0.2, new ParsedQuery(null, new DateOnly(2026, 12, 1), null, null), false, null));
        var (service, _) = Create(DevLink, nlu);
        var low = await service.HandleTextAsync("u1", "mai mưa không", default);
        Assert.Equal(ChatStep.Weather, low.Step); // ý định đoán bằng từ khóa, ngày vẫn lấy từ mô hình
        Assert.Equal("phobert", low.ParsedBy);

        nlu.Fail = true;
        var failed = await service.HandleTextAsync("u2", "cầu lông tối nay", default);
        Assert.Equal("keywords", failed.ParsedBy);
        Assert.Equal(ChatStep.Ready, failed.Step);
    }

    [Theory]
    [InlineData("đặt sân bóng đá tối mai", "bóng đá")]
    [InlineData("tối nay đá banh không", "bóng đá")]
    [InlineData("co san bong chuyen ko", "bóng chuyền")]
    [InlineData("sân bóng đá mini giá sao", "bóng đá mini")]
    [InlineData("tối mai cầu lông", null)]
    [InlineData("bóng bàn 7h", null)]
    public void Unsupported_sports_are_recognised(string text, string? expected) =>
        Assert.Equal(expected, ChatIntentRules.UnsupportedSport(text));

    [Theory]
    [InlineData("mai có mưa không", true)]
    [InlineData("thoi tiet thu 7 the nao", true)]
    [InlineData("nên chọn sân trong nhà hay ngoài trời", true)]
    [InlineData("mai mua vot o dau", false)]
    [InlineData("tối mai 7h cầu lông", false)]
    [InlineData("giờ tối nay", false)]
    public void Weather_questions_are_recognised(string text, bool expected) =>
        Assert.Equal(expected, ChatIntentRules.AsksWeather(text));

    // ---------------------------------------------------------------- luật tư vấn thời tiết

    private static readonly CourtOption[] Courts =
    [
        new(1, "Sân A", "tennis", "outdoor"), new(2, "Sân B", "tennis", "covered"),
        new(3, "Sân C", "tennis", "indoor"), new(3, "Sân C", "tennis", "outdoor"),
    ];

    [Fact]
    public void Rain_recommends_indoor_then_covered_and_never_outdoor()
    {
        var advice = WeatherAdviceRules.Build("tennis", new DateOnly(2026, 12, 1), 19, new HourlyForecast(80, 26, 10, 0), false,
            WeatherRules.Default, Courts);
        Assert.Equal(WeatherCondition.Rain, advice.Condition);
        Assert.Equal(new[] { "indoor", "covered" }, advice.Preferred.AsEnumerable());
        Assert.Equal(new[] { "Sân C", "Sân B" }, advice.Suggestions.Select(s => s.VenueName));
        Assert.Contains("khả năng mưa 80%", advice.Text);
        Assert.Contains("trong nhà", advice.Text);
    }

    [Fact]
    public void Nice_weather_puts_outdoor_courts_first()
    {
        var advice = WeatherAdviceRules.Build("tennis", new DateOnly(2026, 12, 1), 7, new HourlyForecast(10, 25, 8, 2), false,
            WeatherRules.Default, Courts);
        Assert.Equal(WeatherCondition.Nice, advice.Condition);
        Assert.Equal("outdoor", advice.Suggestions[0].Environment);
        Assert.Contains("ngoài trời", advice.Text);
    }

    [Fact]
    public void Hot_or_unknown_weather_recommends_sheltered_courts()
    {
        var hot = WeatherAdviceRules.Build(null, new DateOnly(2026, 12, 1), 13, new HourlyForecast(5, 36, 5, 10), false,
            WeatherRules.Default, Courts);
        Assert.Equal(WeatherCondition.Hot, hot.Condition);
        Assert.Equal("indoor", hot.Preferred[0]);
        var unknown = WeatherAdviceRules.Build(null, new DateOnly(2026, 12, 20), 18, null, true, WeatherRules.Default, Courts);
        Assert.Equal(WeatherCondition.Unknown, unknown.Condition);
        Assert.Contains("7 ngày", unknown.Text);
    }

    [Theory]
    [InlineData(null, null, 10, 2026, 11, 30, 18)]  // không nói gì: hôm nay 18h
    [InlineData(null, null, 19, 2026, 11, 30, 20)]  // đã quá 18h: giờ kế tiếp
    [InlineData(null, null, 23, 2026, 12, 1, 18)]   // quá 22h: sang mai
    [InlineData(1, null, 23, 2026, 12, 1, 18)]      // nói "mai": 18h ngày mai
    [InlineData(1, 7, 10, 2026, 12, 1, 7)]
    public void Weather_time_defaults(int? addDays, int? hour, int nowHour, int y, int m, int d, int expectedHour)
    {
        var localNow = new DateTimeOffset(2026, 11, 30, nowHour, 0, 0, TimeSpan.FromHours(7));
        DateOnly? date = addDays is int a ? new DateOnly(2026, 11, 30).AddDays(a) : null;
        Assert.Equal((new DateOnly(y, m, d), expectedHour), WeatherAdviceRules.ResolveTime(date, hour, localNow));
    }

    [Fact]
    public async Task Advisor_uses_courts_of_the_sport_and_the_cached_forecast()
    {
        var weather = new FakeForecast(new HourlyForecast(70, 27, 12, 0));
        var advisor = new WeatherAdvisor(new FakeVenues(), weather, new NoSettings());
        var advice = await advisor.AdviseAsync("badminton", new DateOnly(2026, 12, 1), null, Now, default);
        Assert.Equal(WeatherCondition.Rain, advice.Condition);
        Assert.Equal(new[] { 2L }, weather.VenueIds);                                    // chỉ cụm có sân cầu lông
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.FromHours(7)), weather.Hour);
        Assert.Equal("Sân Mái", Assert.Single(advice.Suggestions).VenueName);
    }

    [Fact]
    public void PhoBERT_answer_is_validated()
    {
        const string body = """
            {"intent":"ask_weather","confidence":0.93,"parsed":{"sport":"tennis","other_sport":null,"date":"2026-12-01",
             "hour":19,"time":"19:00","any_time":false,"radius_km":120,"near":true}}
            """;
        var r = HttpNluClient.ReadAnswer(body, new DateOnly(2026, 11, 30));
        Assert.Equal(ChatIntent.AskWeather, r.Intent);
        Assert.Equal(new ParsedQuery("tennis", new DateOnly(2026, 12, 1), 19, null), r.Query); // 120 km bị loại
        var weird = HttpNluClient.ReadAnswer("""{"intent":"hack","parsed":{"sport":"chess","other_sport":"bóng đá"}}""", new DateOnly(2026, 11, 30));
        Assert.Equal(ChatIntent.OutOfScope, weird.Intent);
        Assert.Null(weird.Query.Sport);
        Assert.Equal("bóng đá", weird.OtherSport);
        Assert.Equal(0.0, weird.Confidence);
    }

    private static (ChatSimService Service, MemoryChatContextStore Store) Create(
        string launchUrl, INluClient? nlu = null, IWeatherAdvisor? weather = null)
    {
        var options = new StaticOptions(new ZaloOptions { MiniAppLaunchUrl = launchUrl });
        var store = new MemoryChatContextStore(new MemoryCache(new MemoryCacheOptions()), options);
        return (new ChatSimService(store, new NoLlm(), nlu ?? new FakeNlu(null), weather ?? new FakeAdvisor(), options,
            new FixedClock(Now), NullLogger<ChatSimService>.Instance), store);
    }

    private sealed class FakeNlu(NluResult? next) : INluClient
    {
        public NluResult? Next { get; set; } = next;
        public bool Fail { get; set; }
        public bool IsConfigured => Next is not null;
        public double MinConfidence => 0.5;
        public Task<NluResult> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken) =>
            Fail ? throw new QueryParseException("serve.py tắt") : Task.FromResult(Next!);
    }

    private sealed class FakeAdvisor : IWeatherAdvisor
    {
        public string? Sport { get; private set; }
        public DateOnly? Date { get; private set; }
        public int? Hour { get; private set; }
        public Task<WeatherAdvice> AdviseAsync(string? sport, DateOnly? date, int? hour, DateTimeOffset now, CancellationToken cancellationToken)
        {
            (Sport, Date, Hour) = (sport, date, hour);
            return Task.FromResult(new WeatherAdvice(date ?? new DateOnly(2026, 11, 30), hour ?? 18, WeatherCondition.Rain, null, false,
                ["indoor", "covered"], [], "TƯ VẤN: nên chọn sân trong nhà."));
        }
    }

    private sealed class FakeVenues : IVenueRepository
    {
        private static VenueSummary V(long id, string name) =>
            new(id, name, "", 10.77, 106.7, new TimeOnly(6, 0), new TimeOnly(22, 0), "[]", "[]", [], [], null, false);

        public Task<IReadOnlyList<VenueSummary>> GetApprovedSummariesAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VenueSummary>>([V(1, "Sân Trời"), V(2, "Sân Mái")]);

        public Task<IReadOnlyList<CourtInfo>> GetActiveCourtsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CourtInfo>>([
                new(10, 1, "tennis", "T1", "outdoor"), new(11, 2, "badminton", "C1", "covered"), new(12, 2, "badminton", "C2", "outdoor"),
                new(13, 9, "badminton", "Chưa duyệt", "indoor"),
            ]);

        public Task<IReadOnlyList<PriceRuleInfo>> GetPriceRulesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceRuleInfo>>([]);
    }

    private sealed class FakeForecast(HourlyForecast forecast) : IWeatherForecastService
    {
        public List<long> VenueIds { get; } = [];
        public DateTimeOffset Hour { get; private set; }
        public Task<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>> GetAsync(
            IReadOnlyList<VenuePoint> venues, IReadOnlyCollection<DateTimeOffset> hours, CancellationToken cancellationToken)
        {
            VenueIds.AddRange(venues.Select(v => v.Id));
            Hour = hours.Single();
            return Task.FromResult<IReadOnlyDictionary<(long, DateTimeOffset), HourlyForecast>>(
                venues.ToDictionary(v => (v.Id, Hour), _ => forecast));
        }
    }

    private sealed class NoSettings : ISettingRepository
    {
        public Task<string?> GetValueAsync(string key, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class NoLlm : IQueryTextParser
    {
        public bool IsConfigured => false;
        public Task<ParsedQuery> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Không được gọi LLM trong test.");
    }

    private sealed class StaticOptions(ZaloOptions value) : IOptionsMonitor<ZaloOptions>
    {
        public ZaloOptions CurrentValue => value;
        public ZaloOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<ZaloOptions, string?> listener) => null;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
