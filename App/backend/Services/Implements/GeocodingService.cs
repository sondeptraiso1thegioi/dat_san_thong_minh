using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>Giữ khoảng cách tối thiểu 1 giây giữa các lần gọi Nominatim, tính chung cho mọi người dùng (singleton).</summary>
public sealed class NominatimThrottle(TimeProvider clock)
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1.1);
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset last = DateTimeOffset.MinValue;

    public static TimeSpan WaitNeeded(DateTimeOffset lastCall, DateTimeOffset now)
    {
        var wait = lastCall + MinInterval - now;
        return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
    }

    public async Task<T> RunAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var wait = WaitNeeded(last, clock.GetUtcNow());
            if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, cancellationToken);
            try { return await call(); }
            finally { last = clock.GetUtcNow(); }
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>
/// Tìm tọa độ theo địa chỉ (Nominatim, chỉ trong Việt Nam). Chỉ gọi khi người dùng bấm nút, kết quả lưu cache 1 ngày.
/// Không tìm thấy với số nhà thì thử lại một lần sau khi bỏ số nhà (dữ liệu số nhà ở Việt Nam trên OSM còn ít).
/// </summary>
public sealed class GeocodingService(HttpClient http, IOptions<GeocodingOptions> options, IMemoryCache cache,
    NominatimThrottle throttle, ILogger<GeocodingService> logger) : IGeocodingService
{
    public const int MinLength = 3;
    public const int MaxLength = 200;
    public const int Limit = 5;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(1);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex HouseNumber = new(@"^\s*(?:(?:số|so|sn|nhà|nha)\s*)?\d+[a-z]?(?:[/-]\d+[a-z]?)*\s*,?\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public async Task<IReadOnlyList<GeocodeResultDto>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var text = Normalize(query);
        if (text.Length < MinLength) throw new ApiException(400, "VALIDATION_ERROR", "Nhập địa chỉ ít nhất 3 ký tự.");
        if (text.Length > MaxLength) throw new ApiException(400, "VALIDATION_ERROR", "Địa chỉ tối đa 200 ký tự.");

        var key = "geocode:" + text.ToLowerInvariant();
        if (cache.TryGetValue(key, out IReadOnlyList<GeocodeResultDto>? cached) && cached is not null) return cached;

        var results = await FetchAsync(text, cancellationToken);
        var withoutNumber = WithoutHouseNumber(text);
        if (results.Count == 0 && withoutNumber is not null)
            results = await FetchAsync(withoutNumber, cancellationToken);

        cache.Set(key, results, CacheLifetime);
        return results;
    }

    public static string Normalize(string? query) => Spaces.Replace((query ?? "").Trim(), " ");

    /// <summary>"Số 2 Ngọc Trục, Đại Mỗ" → "Ngọc Trục, Đại Mỗ"; không có số nhà ở đầu thì null.</summary>
    public static string? WithoutHouseNumber(string text)
    {
        var stripped = HouseNumber.Replace(text, "", 1).Trim().TrimStart(',').Trim();
        return stripped.Length >= MinLength && stripped != text ? stripped : null;
    }

    private async Task<IReadOnlyList<GeocodeResultDto>> FetchAsync(string text, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var url = $"{settings.BaseUrl.TrimEnd('/')}/search?format=jsonv2&countrycodes=vn&accept-language=vi&limit={Limit}&q={Uri.EscapeDataString(text)}";
        try
        {
            return await throttle.RunAsync(async () =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", settings.UserAgent);
                using var response = await http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("Nominatim trả {Status}.", (int)response.StatusCode);
                    throw new ApiException(503, "GEOCODE_UNAVAILABLE", (int)response.StatusCode is 403 or 429
                        ? "Dịch vụ tìm địa chỉ đang giới hạn lượt gọi. Vui lòng thử lại sau hoặc chạm trực tiếp lên bản đồ."
                        : "Chưa tìm được địa chỉ lúc này. Vui lòng thử lại hoặc chạm trực tiếp lên bản đồ.");
                }
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                return Parse(doc.RootElement);
            }, cancellationToken);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(error, "Không gọi được Nominatim.");
            throw new ApiException(503, "GEOCODE_UNAVAILABLE", "Chưa tìm được địa chỉ lúc này. Vui lòng thử lại hoặc chạm trực tiếp lên bản đồ.");
        }
    }

    /// <summary>Đọc mảng kết quả jsonv2; bỏ điểm ngoài khu vực hỗ trợ. Tách riêng để test.</summary>
    public static IReadOnlyList<GeocodeResultDto> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array) return [];
        var results = new List<GeocodeResultDto>();
        foreach (var item in root.EnumerateArray())
        {
            if (!TryNumber(item, "lat", out var lat) || !TryNumber(item, "lon", out var lng)) continue;
            if (lat is < 8 or > 24 || lng is < 102 or > 110) continue;
            var full = Str(item, "display_name") ?? "";
            var parts = full.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var label = string.Join(", ", parts.Take(3));
            var addressType = Str(item, "addresstype") ?? Str(item, "type") ?? "";
            var category = Str(item, "category") ?? Str(item, "class") ?? "";
            var exact = addressType is "house" or "building" or "amenity"
                || category is "building" or "amenity" or "leisure" or "shop" or "office" or "tourism";
            results.Add(new GeocodeResultDto(label.Length > 0 ? label : full, full, Math.Round(lat, 6), Math.Round(lng, 6), !exact));
        }
        return results;
    }

    private static string? Str(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool TryNumber(JsonElement item, string name, out double value)
    {
        value = 0;
        if (!item.TryGetProperty(name, out var v)) return false;
        return v.ValueKind switch
        {
            JsonValueKind.String => double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value),
            JsonValueKind.Number => v.TryGetDouble(out value) && double.IsFinite(value),
            _ => false,
        };
    }
}
