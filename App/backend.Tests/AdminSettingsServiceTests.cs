using System.Text.Json;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

public sealed class AdminSettingsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Get_reads_seeded_values_and_never_returns_the_llm_key()
    {
        var repo = new FakeRepo(Seed());
        var result = await Create(repo, new LlmOptions { ApiKey = "secret-key", Model = "gemini-3.5-flash-lite" }).GetAsync(CancellationToken.None);

        Assert.Equal(0.08m, result.Settings.CommissionRate);
        Assert.Equal(10, result.Settings.BookingHoldMinutes);
        Assert.Equal(5, result.Settings.DefaultRadiusKm);
        Assert.Equal(new ScoreWeightsDto(0.30, 0.25, 0.25, 0.10, 0.10), result.Settings.Weights);
        Assert.True(result.LlmConfigured);
        Assert.Equal("gemini-3.5-flash-lite", result.LlmModel);
        Assert.False(JsonSerializer.Serialize(result).Contains("secret-key", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Placeholder_llm_config_counts_as_not_configured()
    {
        var result = await Create(new FakeRepo(Seed()), new LlmOptions { ApiKey = "<dán khóa của bạn>", Model = "<tên model>" }).GetAsync(CancellationToken.None);
        Assert.False(result.LlmConfigured);
        Assert.Null(result.LlmModel);
    }

    [Fact]
    public async Task Save_writes_every_key_and_keeps_unknown_weather_fields()
    {
        var repo = new FakeRepo(Seed());
        var input = AdminSettingsService.Defaults with
        {
            CommissionRate = 0.1m, BookingHoldMinutes = 15, DefaultRadiusKm = 7.5, TopK = 3,
            Weights = new ScoreWeightsDto(0.4, 0.2, 0.2, 0.1, 0.1),
            WeatherRules = AdminSettingsService.Defaults.WeatherRules with { RainProbThreshold = 60, Rain = new WeatherScoreDto(0.9, 0.1) },
        };
        var result = await Create(repo).SaveAsync(input, CancellationToken.None);

        Assert.Equal("0.1", repo.Saved!["commission_rate"]);
        Assert.Equal("15", repo.Saved["booking_hold_minutes"]);
        Assert.Equal("7.5", repo.Saved["default_radius_km"]);
        Assert.Equal("""{"distance":0.4,"time":0.2,"weather":0.2,"habit":0.1,"price":0.1}""", repo.Saved["weights"]);
        using var rules = JsonDocument.Parse(repo.Saved["weather_rules"]);
        Assert.Equal(60, rules.RootElement.GetProperty("rain_prob_threshold").GetDouble());
        Assert.Equal(20, rules.RootElement.GetProperty("nice_temp_min").GetDouble()); // Khóa cũ được giữ lại.
        Assert.Equal(0.1, rules.RootElement.GetProperty("score").GetProperty("rain").GetProperty("outdoor").GetDouble());
        Assert.Equal(0.1m, result.Settings.CommissionRate); // Đọc lại đúng giá trị vừa lưu.
        Assert.Equal(3, result.Settings.TopK);
    }

    [Theory]
    [InlineData(0.6, 10, 5.0, 0.3, "hoa hồng")]
    [InlineData(0.08, 0, 5.0, 0.3, "giữ chỗ")]
    [InlineData(0.08, 10, 80.0, 0.3, "Bán kính")]
    [InlineData(0.08, 10, 5.0, 1.5, "trọng số")]
    public async Task Invalid_values_are_rejected_without_saving(double commission, int hold, double radius, double distanceWeight, string hint)
    {
        var repo = new FakeRepo(Seed());
        var input = AdminSettingsService.Defaults with
        {
            CommissionRate = (decimal)commission, BookingHoldMinutes = hold, DefaultRadiusKm = radius,
            Weights = AdminSettingsService.Defaults.Weights with { Distance = distanceWeight },
        };
        var error = await Assert.ThrowsAsync<ApiException>(() => Create(repo).SaveAsync(input, CancellationToken.None));
        Assert.Contains(hint, error.Message);
        Assert.Null(repo.Saved);
    }

    [Fact]
    public async Task All_positive_weights_zero_is_rejected()
    {
        var input = AdminSettingsService.Defaults with { Weights = new ScoreWeightsDto(0, 0, 0, 0, 0.1) };
        var error = await Assert.ThrowsAsync<ApiException>(() => Create(new FakeRepo(Seed())).SaveAsync(input, CancellationToken.None));
        Assert.Equal("VALIDATION_ERROR", error.Code);
    }

    private static AdminSettingsService Create(FakeRepo repo, LlmOptions? llm = null) =>
        new(repo, Options.Create(llm ?? new LlmOptions()), new FixedClock(Now));

    private static List<SettingRow> Seed() =>
    [
        new("weights", """{"distance":0.30,"time":0.25,"weather":0.25,"habit":0.10,"price":0.10}""", Now.AddDays(-3)),
        new("default_radius_km", "5", Now.AddDays(-3)),
        new("time_window_hours", "2", Now.AddDays(-3)),
        new("top_k", "5", Now.AddDays(-3)),
        new("weather_rules", """{"rain_prob_threshold":50,"hot_temp_c":35,"uv_index_threshold":8,"wind_kmh_threshold":30,"nice_temp_min":20,"nice_temp_max":32,"score":{"rain":{"sheltered":1.0,"outdoor":0.0},"hot":{"sheltered":0.8,"outdoor":0.3},"windy":{"sheltered":0.8,"outdoor":0.3},"nice":{"sheltered":0.6,"outdoor":1.0}}}""", Now.AddDays(-3)),
        new("commission_rate", "0.08", Now.AddDays(-3)),
        new("booking_hold_minutes", "10", Now.AddDays(-3)),
    ];

    private sealed class FakeRepo(List<SettingRow> rows) : IAdminSettingRepository
    {
        public Dictionary<string, string>? Saved { get; private set; }
        public Task<IReadOnlyList<SettingRow>> GetAllAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<SettingRow>>(rows.ToList());
        public Task SaveAsync(IReadOnlyDictionary<string, string> values, DateTimeOffset now, CancellationToken c)
        {
            Saved = values.ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var (k, v) in values)
            {
                rows.RemoveAll(r => r.Key == k);
                rows.Add(new SettingRow(k, v, now));
            }
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
