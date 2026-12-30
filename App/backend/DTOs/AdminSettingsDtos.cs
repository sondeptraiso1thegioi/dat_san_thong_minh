namespace DatSan.Api.DTOs;

public sealed record WeatherScoreDto(double Sheltered, double Outdoor);

public sealed record WeatherRulesDto(
    double RainProbThreshold, double HotTempC, double UvIndexThreshold, double WindKmhThreshold,
    WeatherScoreDto Rain, WeatherScoreDto Hot, WeatherScoreDto Windy, WeatherScoreDto Nice);

/// <summary>Các giá trị trong ai_settings mà admin chỉnh được. CommissionRate là tỷ lệ 0–0.5 (8% = 0.08).</summary>
public sealed record AdminSettingsDto(
    decimal CommissionRate, int BookingHoldMinutes, double DefaultRadiusKm, int TimeWindowHours, int TopK,
    ScoreWeightsDto Weights, WeatherRulesDto WeatherRules);

/// <summary>Llm: chỉ cho biết đã cấu hình khóa hay chưa và tên model; không bao giờ trả khóa.</summary>
public sealed record AdminSettingsResponse(AdminSettingsDto Settings, AdminSettingsDto Defaults, bool LlmConfigured, string? LlmModel, DateTimeOffset? UpdatedAt);
