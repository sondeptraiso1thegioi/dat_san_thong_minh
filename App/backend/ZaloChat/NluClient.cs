using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using DatSan.Api.Config;
using DatSan.Api.Recommendation;
using Microsoft.Extensions.Options;

namespace DatSan.Api.ZaloChat;

/// <summary>Kết quả mô hình PhoBERT: ý định, độ tin cậy, các trường đã chuẩn hóa và môn không hỗ trợ (nếu có).</summary>
public sealed record NluResult(string Intent, double Confidence, ParsedQuery Query, bool AnyTime, string? OtherSport);

public interface INluClient
{
    bool IsConfigured { get; }
    double MinConfidence { get; }
    /// <summary>Gọi serve.py; ném <see cref="QueryParseException"/> khi không kết nối được hoặc trả về sai dạng.</summary>
    Task<NluResult> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken);
}

/// <summary>Gọi dịch vụ PhoBERT chạy cục bộ (ml/nlu/serve.py): POST {BaseUrl}/parse {"text", "now"}.</summary>
public sealed class HttpNluClient(HttpClient http, IOptions<NluOptions> options) : INluClient
{
    public bool IsConfigured => options.Value.IsConfigured;
    public double MinConfidence => Math.Clamp(options.Value.MinConfidence, 0, 1);

    public async Task<NluResult> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken)
    {
        var url = options.Value.BaseUrl.Trim().TrimEnd('/') + "/parse";
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync(url, new { text, now = localNow.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) },
                cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new QueryParseException("Không kết nối được dịch vụ PhoBERT (serve.py).", error);
        }
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new QueryParseException($"Dịch vụ PhoBERT lỗi {(int)response.StatusCode}.");
            return ReadAnswer(body, DateOnly.FromDateTime(localNow.DateTime));
        }
    }

    /// <summary>Đọc JSON của serve.py và kiểm tra lại từng trường (không tin mù đầu ra của mô hình). Tách riêng để test.</summary>
    public static NluResult ReadAnswer(string body, DateOnly today)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var intent = root.GetProperty("intent").GetString() ?? "";
            if (!ChatIntent.All.Contains(intent)) intent = ChatIntent.OutOfScope;
            var confidence = root.TryGetProperty("confidence", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0;
            var p = root.GetProperty("parsed");
            string? Str(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int? Int(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
            double? Num(string key) => p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            DateOnly? date = DateOnly.TryParseExact(Str("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            var anyTime = p.TryGetProperty("any_time", out var a) && a.ValueKind == JsonValueKind.True;
            var other = Str("other_sport")?.Trim();
            return new NluResult(intent, Math.Clamp(confidence, 0, 1),
                QueryRules.Clean(Str("sport"), date, Int("hour"), Num("radius_km"), today), anyTime,
                string.IsNullOrEmpty(other) || other.Length > 40 ? null : other);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new QueryParseException("Dịch vụ PhoBERT trả về dữ liệu không đúng dạng.", error);
        }
    }
}
