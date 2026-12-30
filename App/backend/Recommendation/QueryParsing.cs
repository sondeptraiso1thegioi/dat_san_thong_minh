using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DatSan.Api.Config;
using DatSan.Api.Services.Implements;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Recommendation;

/// <summary>Những gì hiểu được từ câu người chơi gõ; trường nào không rõ thì null.</summary>
public sealed record ParsedQuery(string? Sport, DateOnly? Date, int? Hour, double? RadiusKm);

public static class QueryRules
{
    public static readonly string[] Sports = ["tennis", "pickleball", "badminton", "table_tennis"];

    /// <summary>Kiểm tra lại mọi trường (kể cả từ LLM): sai thì bỏ, không tin đầu ra của mô hình.</summary>
    public static ParsedQuery Clean(string? sport, DateOnly? date, int? hour, double? radius, DateOnly today) => new(
        sport is not null && Sports.Contains(sport) ? sport : null,
        date is DateOnly d && d >= today && d <= today.AddDays(BookingRules.MaxDaysAhead) ? d : null,
        hour is >= 0 and <= 23 ? hour : null,
        radius is double r && double.IsFinite(r) && r is >= 0.5 and <= 50 ? Math.Round(r, 1) : null);
}

public interface IQueryTextParser
{
    bool IsConfigured { get; }
    /// <summary>Gọi LLM; ném <see cref="QueryParseException"/> khi lỗi mạng, hết hạn mức hoặc trả về không phải JSON.</summary>
    Task<ParsedQuery> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken);
}

public sealed class QueryParseException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Hiểu câu bằng Gemini (generateContent), chỉ yêu cầu trả JSON {sport, date, time, radius_km}.</summary>
public sealed class GeminiQueryParser(HttpClient http, IOptions<LlmOptions> options) : IQueryTextParser
{
    public bool IsConfigured => options.Value.IsConfigured;

    public static string BuildPrompt(string text, DateTimeOffset localNow)
    {
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var weekday = KeywordQueryParser.WeekdayName(today.DayOfWeek);
        return $$"""
            Bạn trích xuất yêu cầu đặt sân thể thao từ câu tiếng Việt. Hôm nay là {{today:yyyy-MM-dd}} ({{weekday}}), bây giờ {{localNow:HH:mm}} giờ Việt Nam.
            Chỉ trả về MỘT đối tượng JSON, không giải thích, đúng dạng:
            {"sport": "tennis" | "pickleball" | "badminton" | "table_tennis" | null, "date": "YYYY-MM-DD" | null, "time": "HH:mm" | null, "radius_km": số | null}
            Quy tắc: cầu lông = badminton, bóng bàn = table_tennis, quần vợt = tennis. "mai" = ngày mai, "thứ bảy" = thứ bảy gần nhất từ hôm nay trở đi.
            "7 giờ tối" = 19:00, "chiều 3 giờ" = 15:00. Chỉ nói buổi mà không nói giờ: tối = 19:00, chiều = 16:00, trưa = 12:00, sáng = 07:00.
            Chỉ điền radius_km khi câu nói rõ số km. Không chắc trường nào thì để null.
            Câu của người dùng: "{{text.Replace("\"", "'")}}"
            """;
    }

    public async Task<ParsedQuery> ParseAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var url = $"{settings.BaseUrl.TrimEnd('/')}/models/{Uri.EscapeDataString(settings.Model.Trim())}:generateContent";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new
            {
                contents = new[] { new { parts = new[] { new { text = BuildPrompt(text, localNow) } } } },
                generationConfig = new { responseMimeType = "application/json", temperature = 0 },
            }),
        };
        request.Headers.Add("x-goog-api-key", settings.ApiKey.Trim());
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new QueryParseException("Không kết nối được Gemini.", error);
        }
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new QueryParseException((int)response.StatusCode switch
                {
                    400 => "Gemini từ chối yêu cầu (kiểm tra tên model hoặc gói miễn phí ở khu vực của bạn).",
                    401 or 403 => "Khóa Gemini không hợp lệ hoặc chưa được bật.",
                    404 => "Không tìm thấy model Gemini đã cấu hình (kiểm tra Llm:Model).",
                    429 => "Đã hết lượt gọi Gemini miễn phí trong lúc này.",
                    _ => $"Gemini lỗi {(int)response.StatusCode}.",
                });
            return ReadAnswer(body, DateOnly.FromDateTime(localNow.DateTime));
        }
    }

    /// <summary>Lấy JSON trong candidates[0].content.parts[0].text rồi kiểm tra từng trường. Tách riêng để test.</summary>
    public static ParsedQuery ReadAnswer(string responseBody, DateOnly today)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            var text = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0]
                .GetProperty("text").GetString() ?? "";
            text = text.Trim();
            if (text.StartsWith("```", StringComparison.Ordinal)) // Phòng khi mô hình bọc trong ```json.
                text = Regex.Replace(text, @"^```(?:json)?\s*|\s*```$", "");
            using var answer = JsonDocument.Parse(text);
            var o = answer.RootElement;
            string? Str(string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            DateOnly? date = DateOnly.TryParseExact(Str("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            int? hour = TimeOnly.TryParseExact(Str("time"), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.Hour : null;
            double? radius = o.TryGetProperty("radius_km", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetDouble() : null;
            return QueryRules.Clean(Str("sport"), date, hour, radius, today);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new QueryParseException("Gemini trả về dữ liệu không đúng dạng JSON.", error);
        }
    }
}

/// <summary>
/// Bộ đọc từ khóa tiếng Việt: dùng khi chưa cấu hình LLM hoặc LLM lỗi, để demo không phụ thuộc mạng.
/// Hiểu môn, "hôm nay/mai/ngày kia/thứ X/dd/mm", giờ kiểu "19h", "7 giờ tối", "18:30", và "5 km".
/// </summary>
public static class KeywordQueryParser
{
    public static ParsedQuery Parse(string text, DateTimeOffset localNow)
    {
        var s = " " + Regex.Replace(VenueCards.Fold(text), @"\s+", " ") + " ";
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var original = text.Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
        return QueryRules.Clean(Sport(s), Date(s, today), Hour(s, original) ?? PartOfDayHour(s, original), Radius(s), today);
    }

    private static string? Sport(string s) =>
        Has(s, "bong ban", "ping pong", "table tennis") ? "table_tennis"
        : Has(s, "pickleball", "pickle ball", "pickle") ? "pickleball"
        : Has(s, "cau long", "badminton") ? "badminton"
        : Has(s, "tennis", "quan vot") ? "tennis"
        : null;

    private static DateOnly? Date(string s, DateOnly today)
    {
        var m = DayMonthRegex.Match(s);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var dd) && int.TryParse(m.Groups[2].Value, out var mm))
        {
            var year = today.Year;
            if (DateOnly.TryParseExact($"{year:0000}-{mm:00}-{dd:00}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d < today ? d.AddYears(1) : d;
        }
        if (Has(s, "ngay kia", "ngay mot")) return today.AddDays(2);
        if (Has(s, "ngay mai", " mai ")) return today.AddDays(1);
        if (Has(s, "hom nay", "toi nay", "chieu nay", "sang nay", "trua nay")) return today;
        var weekday = Weekday(s);
        if (weekday is DayOfWeek w)
        {
            var diff = ((int)w - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(diff);
        }
        return null;
    }

    private static DayOfWeek? Weekday(string s)
    {
        if (Has(s, "chu nhat", " cn ")) return DayOfWeek.Sunday;
        var m = WeekdayPatternRegex.Match(s);
        if (!m.Success) return null;
        return m.Groups[1].Value switch
        {
            "2" or "hai" => DayOfWeek.Monday, "3" or "ba" => DayOfWeek.Tuesday, "4" or "tu" => DayOfWeek.Wednesday,
            "5" or "nam" => DayOfWeek.Thursday, "6" or "sau" => DayOfWeek.Friday, "7" or "bay" => DayOfWeek.Saturday,
            _ => null,
        };
    }

    private static int? Hour(string s, string original)
    {
        var m = HourPatternRegex.Match(s);
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out var hour)) return null;
        // Bỏ dấu thì "tôi" và "tối" đều thành "toi", nên xét "tối" trên chuỗi còn dấu;
        // với câu gõ không dấu chỉ nhận các cụm rõ nghĩa như "toi nay", "buoi toi", "7h toi".
        var evening = original.Contains("tối") || original.Contains("chiều") || Has(s, " pm ", "chieu", "toi nay", "buoi toi", "gio toi", "h toi");
        if (evening && hour is >= 1 and <= 11) hour += 12;
        return hour is >= 0 and <= 23 ? hour : null;
    }

    /// <summary>Chỉ nói buổi mà không nói giờ: tối → 19h, chiều → 16h, trưa → 12h, sáng → 7h.</summary>
    private static int? PartOfDayHour(string s, string original) =>
        original.Contains("tối") || Has(s, "toi nay", "buoi toi", "toi mai") ? 19
        : original.Contains("chiều") || Has(s, "chieu") ? 16
        : original.Contains("trưa") || Has(s, "trua") ? 12
        : original.Contains("sáng") || Has(s, "sang nay", "buoi sang", "sang mai") ? 7
        : null;

    private static double? Radius(string s)
    {
        var m = RadiusPatternRegex.Match(s);
        return m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var km) ? km : null;
    }

    private static bool Has(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.Ordinal));

    public static string WeekdayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Sunday => "Chủ nhật", DayOfWeek.Monday => "thứ hai", DayOfWeek.Tuesday => "thứ ba",
        DayOfWeek.Wednesday => "thứ tư", DayOfWeek.Thursday => "thứ năm", DayOfWeek.Friday => "thứ sáu", _ => "thứ bảy",
    };

    private static readonly Regex DayMonthRegex = new(@"(?<![\d/])(\d{1,2})/(\d{1,2})(?![\d/])", RegexOptions.Compiled);
    private static readonly Regex WeekdayPatternRegex = new(@"\bthu (2|3|4|5|6|7|hai|ba|tu|nam|sau|bay)\b", RegexOptions.Compiled);
    private static readonly Regex HourPatternRegex = new(@"\b(\d{1,2})\s*(?:h|gio|:\d{2})(?:\s*\d{2})?\b", RegexOptions.Compiled);
    private static readonly Regex RadiusPatternRegex = new(@"(\d+(?:[.,]\d+)?)\s*km\b", RegexOptions.Compiled);
}
