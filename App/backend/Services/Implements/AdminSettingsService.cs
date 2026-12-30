using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>
/// Tab Cấu hình của admin: tỷ lệ hoa hồng, phút giữ chỗ và tham số module AI trong ai_settings.
/// Đọc bằng đúng các hàm parse mà nghiệp vụ dùng, nên màn hình luôn hiện giá trị đang có hiệu lực.
/// </summary>
public sealed class AdminSettingsService(IAdminSettingRepository repository, IOptions<LlmOptions> llm, TimeProvider clock)
    : IAdminSettingsService
{
    public const decimal MaxCommissionRate = 0.5m;

    public static readonly AdminSettingsDto Defaults = new(
        PaymentRules.DefaultCommissionRate, BookingRules.DefaultHoldMinutes, PlayerHomeService.FallbackRadiusKm, 2, 5,
        ToDto(ScoreWeights.Default), ToDto(WeatherRules.Default));

    public async Task<AdminSettingsResponse> GetAsync(CancellationToken cancellationToken)
    {
        var rows = await repository.GetAllAsync(cancellationToken);
        var values = rows.ToDictionary(r => r.Key, r => r.Value);
        string? Get(string key) => values.GetValueOrDefault(key);
        var settings = new AdminSettingsDto(
            PaymentRules.ParseCommissionRate(Get("commission_rate")),
            BookingRules.ParseHoldMinutes(Get("booking_hold_minutes")),
            PlayerHomeService.ParseRadius(Get("default_radius_km")),
            SettingJson.Int(Get("time_window_hours"), 2, 0, 6),
            SettingJson.Int(Get("top_k"), 5, 1, 20),
            ToDto(ScoreWeights.Parse(Get("weights"))),
            ToDto(WeatherRules.Parse(Get("weather_rules"))));
        var options = llm.Value;
        return new AdminSettingsResponse(settings, Defaults, options.IsConfigured, options.IsConfigured ? options.Model.Trim() : null,
            rows.Count == 0 ? null : rows.Max(r => r.UpdatedAt));
    }

    public async Task<AdminSettingsResponse> SaveAsync(AdminSettingsDto s, CancellationToken cancellationToken)
    {
        Validate(s);
        var existing = (await repository.GetAllAsync(cancellationToken)).ToDictionary(r => r.Key, r => r.Value);
        var inv = CultureInfo.InvariantCulture;
        var values = new Dictionary<string, string>
        {
            ["commission_rate"] = decimal.Round(s.CommissionRate, 4).ToString("0.####", inv),
            ["booking_hold_minutes"] = s.BookingHoldMinutes.ToString(inv),
            ["default_radius_km"] = Math.Round(s.DefaultRadiusKm, 1).ToString("0.#", inv),
            ["time_window_hours"] = s.TimeWindowHours.ToString(inv),
            ["top_k"] = s.TopK.ToString(inv),
            ["weights"] = new JsonObject
            {
                ["distance"] = R(s.Weights.Distance), ["time"] = R(s.Weights.Time), ["weather"] = R(s.Weights.Weather),
                ["habit"] = R(s.Weights.Habit), ["price"] = R(s.Weights.Price),
            }.ToJsonString(),
            ["weather_rules"] = MergeWeatherRules(existing.GetValueOrDefault("weather_rules"), s.WeatherRules),
        };
        await repository.SaveAsync(values, clock.GetUtcNow(), cancellationToken);
        return await GetAsync(cancellationToken);
    }

    /// <summary>Giữ các khóa khác đang có trong weather_rules (ví dụ nice_temp_min/max), chỉ ghi đè phần admin chỉnh.</summary>
    public static string MergeWeatherRules(string? existingJson, WeatherRulesDto r)
    {
        JsonObject root;
        try { root = JsonNode.Parse(existingJson ?? "") as JsonObject ?? []; }
        catch (JsonException) { root = []; }
        root["rain_prob_threshold"] = R(r.RainProbThreshold);
        root["hot_temp_c"] = R(r.HotTempC);
        root["uv_index_threshold"] = R(r.UvIndexThreshold);
        root["wind_kmh_threshold"] = R(r.WindKmhThreshold);
        root["score"] = new JsonObject
        {
            ["rain"] = Score(r.Rain), ["hot"] = Score(r.Hot), ["windy"] = Score(r.Windy), ["nice"] = Score(r.Nice),
        };
        return root.ToJsonString();
    }

    public static void Validate(AdminSettingsDto s)
    {
        Require(s.CommissionRate is >= 0m and <= MaxCommissionRate, "Tỷ lệ hoa hồng từ 0% đến 50%.");
        Require(s.BookingHoldMinutes is >= 1 and <= 60, "Thời gian giữ chỗ từ 1 đến 60 phút.");
        Require(Finite(s.DefaultRadiusKm) && s.DefaultRadiusKm is >= 0.5 and <= 50, "Bán kính mặc định từ 0,5 đến 50 km.");
        Require(s.TimeWindowHours is >= 0 and <= 6, "Khoảng giờ quanh giờ muốn chơi từ 0 đến 6 giờ.");
        Require(s.TopK is >= 1 and <= 20, "Số gợi ý trả về từ 1 đến 20.");
        var w = s.Weights;
        Require(new[] { w.Distance, w.Time, w.Weather, w.Habit, w.Price }.All(x => Finite(x) && x is >= 0 and <= 1),
            "Mỗi trọng số từ 0 đến 1.");
        Require(w.Distance + w.Time + w.Weather + w.Habit > 0, "Cần ít nhất một trọng số cộng điểm lớn hơn 0.");
        var r = s.WeatherRules;
        Require(Finite(r.RainProbThreshold) && r.RainProbThreshold is >= 0 and <= 100, "Ngưỡng xác suất mưa từ 0 đến 100%.");
        Require(Finite(r.HotTempC) && r.HotTempC is >= 20 and <= 50, "Ngưỡng nắng nóng từ 20 đến 50°C.");
        Require(Finite(r.UvIndexThreshold) && r.UvIndexThreshold is >= 0 and <= 15, "Ngưỡng UV từ 0 đến 15.");
        Require(Finite(r.WindKmhThreshold) && r.WindKmhThreshold is >= 5 and <= 150, "Ngưỡng gió từ 5 đến 150 km/h.");
        Require(new[] { r.Rain, r.Hot, r.Windy, r.Nice }.All(x => Finite(x.Sheltered) && Finite(x.Outdoor)
            && x.Sheltered is >= 0 and <= 1 && x.Outdoor is >= 0 and <= 1), "Điểm thời tiết từ 0 đến 1.");
    }

    private static ScoreWeightsDto ToDto(ScoreWeights w) => new(w.Distance, w.Time, w.Weather, w.Habit, w.Price);

    private static WeatherRulesDto ToDto(WeatherRules r) => new(
        r.RainProbThreshold, r.HotTempC, r.UvIndexThreshold, r.WindKmhThreshold,
        new(r.Rain.Sheltered, r.Rain.Outdoor), new(r.Hot.Sheltered, r.Hot.Outdoor),
        new(r.Windy.Sheltered, r.Windy.Outdoor), new(r.Nice.Sheltered, r.Nice.Outdoor));

    private static JsonObject Score(WeatherScoreDto s) => new() { ["sheltered"] = R(s.Sheltered), ["outdoor"] = R(s.Outdoor) };
    private static double R(double value) => Math.Round(value, 3);
    private static bool Finite(double value) => double.IsFinite(value);

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new ApiException(400, "VALIDATION_ERROR", message);
    }
}
