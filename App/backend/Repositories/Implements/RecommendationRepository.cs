using DatSan.Api.Data;
using DatSan.Api.Models;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class RecommendationRepository(AppDbContext db) : IRecommendationRepository, ISuggestionLogRepository
{
    public async Task<IReadOnlyList<BusyInterval>> GetBusyIntervalsAsync(
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.StartAt < to && from < b.EndAt
                && (b.Status == "confirmed" || (b.Status == "pending" && b.HoldExpiresAt > now)))
            .Select(b => new BusyInterval(b.CourtId, b.StartAt, b.EndAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, int>> GetHabitCountsAsync(long userId, CancellationToken cancellationToken) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.UserId == userId && (b.Status == "confirmed" || b.Status == "completed"))
            .GroupBy(b => b.CourtId)
            .Select(g => new { CourtId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CourtId, x => x.Count, cancellationToken);

    public async Task<IReadOnlyList<CachedForecast>> GetForecastsAsync(
        IReadOnlyCollection<long> venueIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var rows = await db.WeatherCache.AsNoTracking()
            .Where(w => venueIds.Contains(w.VenueId) && w.ForecastHour >= from && w.ForecastHour <= to)
            .ToListAsync(cancellationToken);
        return rows.Select(w => new CachedForecast(w.VenueId, w.ForecastHour,
            new HourlyForecast(w.RainProb, (double?)w.TempC, (double?)w.WindKmh, (double?)w.UvIndex), w.FetchedAt)).ToList();
    }

    public async Task SaveForecastsAsync(long venueId, IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)> rows,
        DateTimeOffset fetchedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.WeatherCache.Where(w => w.VenueId == venueId).ExecuteDeleteAsync(cancellationToken);
        db.WeatherCache.AddRange(rows
            .GroupBy(r => r.Hour).Select(g => g.First()) // Một dòng mỗi giờ (khóa chính venue_id + forecast_hour).
            .Select(r => new WeatherCache
            {
                VenueId = venueId, ForecastHour = r.Hour, FetchedAt = fetchedAt,
                RainProb = r.Forecast.RainProb is double rain ? (short)Math.Clamp(Math.Round(rain), 0, 100) : null,
                TempC = ToDecimal(r.Forecast.TempC, 999.9), WindKmh = ToDecimal(r.Forecast.WindKmh, 9999.9),
                UvIndex = ToDecimal(r.Forecast.UvIndex, 999.9),
            }));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Một request khác vừa lưu cùng cụm sân: dữ liệu của họ cũng mới, bỏ qua bản này.
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<long> AddLogAsync(long userId, string queryJson, string shownItemsJson, CancellationToken cancellationToken)
    {
        var log = new SuggestionLog { UserId = userId, Query = queryJson, ShownItems = shownItemsJson };
        db.SuggestionLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);
        return log.Id;
    }

    public Task<bool> BelongsToAsync(long logId, long userId, CancellationToken cancellationToken) =>
        db.SuggestionLogs.AnyAsync(l => l.Id == logId && l.UserId == userId, cancellationToken);

    public Task MarkChosenAsync(long logId, long userId, string chosenJson, CancellationToken cancellationToken) =>
        db.SuggestionLogs.Where(l => l.Id == logId && l.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ChosenItem, chosenJson), cancellationToken);

    private static decimal? ToDecimal(double? value, double max) =>
        value is double v && double.IsFinite(v) ? (decimal)Math.Round(Math.Clamp(v, -max, max), 1) : null;
}
