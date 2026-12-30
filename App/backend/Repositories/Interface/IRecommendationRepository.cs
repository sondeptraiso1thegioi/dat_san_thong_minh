using DatSan.Api.Recommendation;

namespace DatSan.Api.Repositories.Interface;

// BusyInterval dùng chung với IPlayerBookingRepository.
public sealed record CachedForecast(long VenueId, DateTimeOffset Hour, HourlyForecast Forecast, DateTimeOffset FetchedAt);

/// <summary>Dữ liệu cho module gợi ý: lịch bận, thói quen, cache thời tiết, nhật ký gợi ý.</summary>
public interface IRecommendationRepository
{
    /// <summary>Booking đã xác nhận hoặc đang giữ chỗ còn hạn, chồng lên [from, to).</summary>
    Task<IReadOnlyList<BusyInterval>> GetBusyIntervalsAsync(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Số booking confirmed/completed của người chơi theo từng sân con (thành phần H).</summary>
    Task<IReadOnlyDictionary<long, int>> GetHabitCountsAsync(long userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CachedForecast>> GetForecastsAsync(IReadOnlyCollection<long> venueIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Thay toàn bộ dự báo đã lưu của cụm sân bằng bản mới tải.</summary>
    Task SaveForecastsAsync(long venueId, IReadOnlyList<(DateTimeOffset Hour, HourlyForecast Forecast)> rows, DateTimeOffset fetchedAt, CancellationToken cancellationToken);

    Task<long> AddLogAsync(long userId, string queryJson, string shownItemsJson, CancellationToken cancellationToken);
}

/// <summary>Ghi lựa chọn của người chơi vào suggestion_logs khi đặt sân từ một gợi ý.</summary>
public interface ISuggestionLogRepository
{
    Task<bool> BelongsToAsync(long logId, long userId, CancellationToken cancellationToken);
    Task MarkChosenAsync(long logId, long userId, string chosenJson, CancellationToken cancellationToken);
}
