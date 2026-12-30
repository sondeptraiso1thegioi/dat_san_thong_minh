namespace DatSan.Api.Config;

/// <summary>Open-Meteo: miễn phí, không cần khóa. Chỉ backend gọi khi có yêu cầu gợi ý.</summary>
public sealed class WeatherOptions
{
    public string BaseUrl { get; init; } = "https://api.open-meteo.com";
    public int TimeoutSeconds { get; init; } = 6;
}

/// <summary>
/// LLM để hiểu câu người chơi gõ (mục 7.1). ApiKey chỉ đặt trong appsettings.Local.json (không commit).
/// Thiếu khóa thì backend dùng bộ đọc từ khóa có sẵn thay vì gọi LLM.
/// </summary>
public sealed class LlmOptions
{
    public string Provider { get; init; } = "gemini";
    public string ApiKey { get; init; } = "";
    public string Model { get; init; } = "";
    public string BaseUrl { get; init; } = "https://generativelanguage.googleapis.com/v1beta";
    public int TimeoutSeconds { get; init; } = 12;

    public bool IsConfigured =>
        string.Equals(Provider, "gemini", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model)
        && !Model.Contains('<') && !ApiKey.Contains('<'); // Còn nguyên chỗ trống mẫu "<...>" thì coi như chưa cấu hình.
}
