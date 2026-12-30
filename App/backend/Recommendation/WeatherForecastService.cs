using DatSan.Api.Repositories.Interface;
using DatSan.Api.Utils;

namespace DatSan.Api.Recommendation;

public sealed record VenuePoint(long Id, double Lat, double Lng);

public interface IWeatherForecastService
{
    /// <summary>Dự báo cho từng (cụm sân, giờ) cần chấm điểm; cặp nào không có dự báo thì vắng mặt (W = 0.5).</summary>
    Task<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>> GetAsync(
        IReadOnlyList<VenuePoint> venues, IReadOnlyCollection<DateTimeOffset> hours, CancellationToken cancellationToken);
}

/// <summary>
/// Thời tiết theo mục 7.4: đọc weather_cache; thiếu hoặc cũ hơn 1 giờ thì gọi Open-Meteo rồi ghi lại cache.
/// Lỗi API hoặc giờ ngoài 7 ngày tới: không có dự báo.
/// </summary>
public sealed class WeatherForecastService(
    IRecommendationRepository data, IWeatherProvider provider, TimeProvider clock, ILogger<WeatherForecastService> logger)
    : IWeatherForecastService
{
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1);
    public const int ForecastDays = 7;
    public const int MaxFetchesPerRequest = 12;

    public async Task<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>> GetAsync(
        IReadOnlyList<VenuePoint> venues, IReadOnlyCollection<DateTimeOffset> hours, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var todayStart = new DateTimeOffset(VietnamTime.ToLocal(now).Date, VietnamTime.Offset);
        var horizon = todayStart.AddDays(ForecastDays); // forecast_days=7: từ 00:00 hôm nay đến hết ngày thứ 7.
        var needed = hours.Where(h => h >= todayStart && h < horizon).Distinct().ToList();
        var result = new Dictionary<(long, DateTimeOffset), HourlyForecast>();
        if (needed.Count == 0 || venues.Count == 0) return result;

        var cached = (await data.GetForecastsAsync(venues.Select(v => v.Id).ToList(), needed.Min(), needed.Max(), cancellationToken))
            .ToLookup(c => c.VenueId);
        var stale = new List<VenuePoint>();
        foreach (var venue in venues)
        {
            var fresh = cached[venue.Id].Where(c => c.FetchedAt > now - CacheLifetime).ToDictionary(c => c.Hour, c => c.Forecast);
            if (needed.All(fresh.ContainsKey))
                foreach (var hour in needed) result[(venue.Id, hour)] = fresh[hour];
            else
                stale.Add(venue);
        }

        if (stale.Count > MaxFetchesPerRequest)
            logger.LogInformation("Chỉ tải thời tiết cho {Max}/{Count} cụm sân trong một lượt gợi ý.", MaxFetchesPerRequest, stale.Count);
        using var gate = new SemaphoreSlim(4);
        var fetched = await Task.WhenAll(stale.Take(MaxFetchesPerRequest).Select(async venue =>
        {
            await gate.WaitAsync(cancellationToken);
            try { return (venue, rows: await provider.GetHourlyAsync(venue.Lat, venue.Lng, cancellationToken)); }
            finally { gate.Release(); }
        }));

        foreach (var (venue, rows) in fetched)
        {
            if (rows is null || rows.Count == 0) continue;
            await data.SaveForecastsAsync(venue.Id, rows, now, cancellationToken); // DbContext không chạy song song nên ghi lần lượt.
            var byHour = rows.GroupBy(r => r.Hour).ToDictionary(g => g.Key, g => g.First().Forecast);
            foreach (var hour in needed)
                if (byHour.TryGetValue(hour, out var forecast)) result[(venue.Id, hour)] = forecast;
        }
        return result;
    }
}
