namespace DatSan.Api.DTOs;

/// <summary>Gửi Text (câu tự nhiên) HOẶC các trường cấu trúc. Time dạng "HH:mm".</summary>
public sealed class RecommendationRequest
{
    public string? Text { get; init; }
    public string? Sport { get; init; }
    public DateOnly? Date { get; init; }
    public string? Time { get; init; }
    public double? RadiusKm { get; init; }
    public double? Lat { get; init; }
    public double? Lng { get; init; }
}

/// <summary>ParsedBy: gemini | keywords (bộ đọc từ khóa) | form.</summary>
public sealed record ParsedQueryDto(string? Sport, DateOnly? Date, string? Time, double? RadiusKm, string ParsedBy);

public sealed record ScoreBreakdownDto(double G, double T, double W, double H, double P);

public sealed record ScoreWeightsDto(double Distance, double Time, double Weather, double Habit, double Price);

/// <summary>Condition: rain | hot | windy | nice | unknown.</summary>
public sealed record RecommendationWeatherDto(string Condition, double? RainProb, double? TempC, double? WindKmh, double? UvIndex);

public sealed record RecommendationItemDto(
    string CourtId, string VenueId, string VenueName, string VenueAddress, double Lat, double Lng,
    string CourtName, string Sport, string Environment, DateOnly Date, int StartHour, DateTimeOffset StartAt, DateTimeOffset EndAt,
    double DistanceKm, long Price, bool IsVip, double Score, ScoreBreakdownDto Breakdown,
    RecommendationWeatherDto Weather, string Reason, string? Warning);

public sealed record RecommendationResponse(
    ParsedQueryDto Parsed, HomeLocationDto Location, int TimeWindowHours, ScoreWeightsDto Weights,
    IReadOnlyList<RecommendationItemDto> Items, int CandidateCount, bool WeatherAvailable,
    string SuggestionLogId, string? Note, DateTimeOffset ServerNow);
