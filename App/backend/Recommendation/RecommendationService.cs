using System.Globalization;
using System.Text.Json;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Utils;

namespace DatSan.Api.Recommendation;

public interface IRecommendationService
{
    Task<RecommendationResponse> RecommendAsync(long userId, RecommendationRequest request, CancellationToken cancellationToken);
}

/// <summary>Câu chưa đủ để gợi ý (thiếu môn): HTTP 422 kèm những gì đã hiểu để app mở form điền tiếp.</summary>
public sealed class NeedMoreInfoException(string message, ParsedQueryDto parsed) : Exception(message)
{
    public ParsedQueryDto Parsed { get; } = parsed;
}

/// <summary>
/// Gợi ý sân thông minh (mục 7): hiểu yêu cầu → vị trí → lọc ứng viên → thời tiết → chấm điểm → lý do → ghi log.
/// Phần chấm điểm nằm ở <see cref="ScoringEngine"/> (hàm thuần, có test riêng).
/// </summary>
public sealed class RecommendationService(
    IUserRepository users, IVenueRepository venues, IRecommendationRepository data, ISettingRepository settings,
    IWeatherForecastService weather, IQueryTextParser llm, TimeProvider clock, ILogger<RecommendationService> logger)
    : IRecommendationService
{
    public const int MaxTextLength = 300;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<RecommendationResponse> RecommendAsync(long userId, RecommendationRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var localNow = VietnamTime.ToLocal(now);
        var today = BookingRules.Today(now);

        // 1. Hiểu yêu cầu.
        var (parsed, parsedBy, note) = await UnderstandAsync(request, localNow, today, cancellationToken);
        if (parsed.Sport is null)
            throw new NeedMoreInfoException("Chưa rõ bạn muốn chơi môn gì. Hãy chọn môn trong form để Sun Sport gợi ý.",
                ToDto(parsed, parsedBy));

        var radius = parsed.RadiusKm ?? PlayerHomeService.ParseRadius(await settings.GetValueAsync("default_radius_km", cancellationToken));
        var (date, hour) = ResolveSlot(parsed, today, localNow, now);
        if (BookingRules.SlotStart(date, hour).AddHours(1) <= now)
            throw new ApiException(400, "SLOT_IN_PAST", "Giờ bạn muốn chơi đã qua. Vui lòng chọn giờ khác.");

        // 2. Vị trí: lat/lng gửi lên, không có thì lấy vị trí ghim trong hồ sơ.
        if (request.Lat.HasValue != request.Lng.HasValue
            || (request.Lat is double rLat && request.Lng is double rLng && !Geo.IsValid(rLat, rLng)))
            throw new ApiException(400, "INVALID_LOCATION", "Vị trí không hợp lệ.");
        var user = await users.FindByIdAsync(userId, cancellationToken)
            ?? throw new ApiException(401, "UNAUTHORIZED", "Vui lòng đăng nhập lại.");
        var location = VenueCards.ResolveLocation(user, request.Lat, request.Lng);
        if (location.Lat is not double lat || location.Lng is not double lng)
            throw new ApiException(400, "LOCATION_REQUIRED",
                "Cần vị trí để gợi ý sân gần bạn: bấm \"Dùng vị trí hiện tại\" hoặc ghim vị trí trong Tài khoản.");

        var weights = ScoreWeights.Parse(await settings.GetValueAsync("weights", cancellationToken));
        var rules = WeatherRules.Parse(await settings.GetValueAsync("weather_rules", cancellationToken));
        var window = SettingJson.Int(await settings.GetValueAsync("time_window_hours", cancellationToken), 2, 0, 6);
        var topK = SettingJson.Int(await settings.GetValueAsync("top_k", cancellationToken), 5, 1, 20);

        // 3. Lọc ứng viên: (sân con, khung 1 giờ) trống, đúng môn, trong bán kính, giờ mở cửa và đã có giá.
        var candidates = await FindCandidatesAsync(userId, parsed.Sport, date, hour, window, radius, lat, lng, now, cancellationToken);

        // 4. Thời tiết theo giờ cho các cụm sân có ứng viên.
        var points = candidates.GroupBy(c => c.VenueId).Select(g => new VenuePoint(g.Key, g.First().VenueLat, g.First().VenueLng)).ToList();
        var forecasts = await weather.GetAsync(points, candidates.Select(c => c.StartAt).Distinct().ToList(), cancellationToken);
        candidates = candidates.Select(c => c with { Forecast = forecasts.GetValueOrDefault((c.VenueId, c.StartAt)) }).ToList();

        // 5–7. Chấm điểm, sắp xếp (VIP không đổi thứ tự), sinh lý do.
        var ranked = ScoringEngine.Rank(candidates, new ScoringContext(hour, radius, window, topK, weights, rules));

        // 8. Ghi log để sau này cập nhật chosen_item khi người chơi đặt từ gợi ý.
        var parsedDto = ToDto(parsed with { Date = date, Hour = hour, RadiusKm = radius }, parsedBy);
        var logId = await data.AddLogAsync(userId,
            JsonSerializer.Serialize(new
            {
                text = request.Text?.Trim(), parsed_by = parsedBy, sport = parsed.Sport, date, time = $"{hour:00}:00",
                radius_km = radius, lat, lng, location_source = location.Source,
            }, Json),
            JsonSerializer.Serialize(ranked.Select(x => new
            {
                court_id = x.Candidate.CourtId, venue_id = x.Candidate.VenueId, start_at = x.Candidate.StartAt,
                score = Math.Round(x.Score, 3), breakdown = Round(x.Breakdown), reason = x.Reason,
            }), Json),
            cancellationToken);

        return new RecommendationResponse(
            parsedDto, location, window, new ScoreWeightsDto(weights.Distance, weights.Time, weights.Weather, weights.Habit, weights.Price),
            ranked.Select(ToDto).ToList(), candidates.Count, forecasts.Count > 0,
            logId.ToString(CultureInfo.InvariantCulture), note, now);
    }

    private async Task<(ParsedQuery Parsed, string ParsedBy, string? Note)> UnderstandAsync(
        RecommendationRequest request, DateTimeOffset localNow, DateOnly today, CancellationToken cancellationToken)
    {
        var form = ParseForm(request, today);
        if (string.IsNullOrWhiteSpace(request.Text)) return (form, "form", null);

        var text = request.Text.Trim();
        if (text.Length > MaxTextLength)
            throw new ApiException(400, "TEXT_TOO_LONG", $"Câu mô tả tối đa {MaxTextLength} ký tự.");
        ParsedQuery fromText;
        string parsedBy;
        string? note = null;
        if (llm.IsConfigured)
        {
            try
            {
                fromText = await llm.ParseAsync(text, localNow, cancellationToken);
                parsedBy = "gemini";
            }
            catch (QueryParseException error)
            {
                logger.LogWarning(error, "Gemini không hiểu được câu; dùng bộ đọc từ khóa.");
                fromText = KeywordQueryParser.Parse(text, localNow);
                parsedBy = "keywords";
                note = $"{error.Message} Sun Sport đã đọc câu bằng từ khóa thay thế.";
            }
        }
        else
        {
            fromText = KeywordQueryParser.Parse(text, localNow);
            parsedBy = "keywords";
        }
        // Trường người chơi chọn thêm trên form lấp chỗ câu chưa nói rõ.
        return (new ParsedQuery(fromText.Sport ?? form.Sport, fromText.Date ?? form.Date, fromText.Hour ?? form.Hour,
            fromText.RadiusKm ?? form.RadiusKm), parsedBy, note);
    }

    /// <summary>Trường cấu trúc từ form; sai định dạng thì báo lỗi rõ ràng thay vì bỏ qua.</summary>
    private static ParsedQuery ParseForm(RecommendationRequest request, DateOnly today)
    {
        var sport = string.IsNullOrWhiteSpace(request.Sport) ? null : request.Sport.Trim();
        if (sport is not null && !QueryRules.Sports.Contains(sport))
            throw new ApiException(400, "INVALID_SPORT", "Môn thể thao không hợp lệ.");
        if (request.Date is DateOnly d && (d < today || d > today.AddDays(BookingRules.MaxDaysAhead)))
            throw new ApiException(400, "INVALID_DATE", $"Chỉ gợi ý được trong {BookingRules.MaxDaysAhead} ngày tới.");
        int? hour = null;
        if (!string.IsNullOrWhiteSpace(request.Time))
        {
            if (!TimeOnly.TryParseExact(request.Time.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                throw new ApiException(400, "INVALID_TIME", "Giờ muốn chơi phải có dạng HH:mm.");
            hour = t.Hour;
        }
        if (request.RadiusKm is double r && (!double.IsFinite(r) || r < 0.5 || r > 50))
            throw new ApiException(400, "INVALID_RADIUS", "Bán kính từ 0,5 đến 50 km.");
        return new ParsedQuery(sport, request.Date, hour, request.RadiusKm);
    }

    /// <summary>Thiếu giờ: hôm nay thì giờ chẵn kế tiếp, ngày khác thì 18:00. Thiếu ngày: hôm nay nếu giờ đó chưa qua, không thì mai.</summary>
    public static (DateOnly Date, int Hour) ResolveSlot(ParsedQuery parsed, DateOnly today, DateTimeOffset localNow, DateTimeOffset now)
    {
        if (parsed.Hour is int hour)
            return (parsed.Date ?? (BookingRules.SlotStart(today, hour) > now ? today : today.AddDays(1)), hour);
        var date = parsed.Date ?? today;
        if (date != today) return (date, 18);
        var next = localNow.Hour + 1;
        return next <= 23 ? (date, next) : (today.AddDays(1), 18);
    }

    private async Task<List<Candidate>> FindCandidatesAsync(long userId, string sport, DateOnly date, int hour, int window,
        double radius, double lat, double lng, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var minHour = Math.Max(0, hour - window);
        var maxHour = Math.Min(23, hour + window);
        var summaries = await venues.GetApprovedSummariesAsync(now, cancellationToken);
        var courtsByVenue = (await venues.GetActiveCourtsAsync(cancellationToken)).Where(c => c.Sport == sport).ToLookup(c => c.VenueId);
        var priceRules = await venues.GetPriceRulesAsync(cancellationToken);
        var busy = (await data.GetBusyIntervalsAsync(
            BookingRules.SlotStart(date, minHour), BookingRules.SlotStart(date, maxHour + 1), now, cancellationToken)).ToLookup(b => b.CourtId);
        var habits = await data.GetHabitCountsAsync(userId, cancellationToken);

        var result = new List<Candidate>();
        foreach (var venue in summaries)
        {
            var courts = courtsByVenue[venue.Id].ToList();
            if (courts.Count == 0) continue;
            var distance = Math.Round(Geo.DistanceKm(lat, lng, venue.Lat, venue.Lng), 2);
            if (distance > radius) continue;
            foreach (var court in courts)
                for (var h = minHour; h <= maxHour; h++)
                {
                    var start = BookingRules.SlotStart(date, h);
                    if (start <= now || !SlotPricing.WithinOpeningHours(venue.OpenTime, venue.CloseTime, h, 1)) continue;
                    if (busy[court.Id].Any(b => BookingRules.Overlaps(b.StartAt, b.EndAt, start, start.AddHours(1)))) continue;
                    if (SlotPricing.PriceFor(priceRules, venue.Id, sport, date.DayOfWeek, h, 1) is not long price) continue;
                    result.Add(new Candidate(court.Id, venue.Id, venue.Name, venue.Address, venue.Lat, venue.Lng,
                        court.Name, sport, court.Environment, start, h, distance, price, venue.IsVip,
                        habits.GetValueOrDefault(court.Id), null));
                }
        }
        return result;
    }

    private static ParsedQueryDto ToDto(ParsedQuery p, string parsedBy) =>
        new(p.Sport, p.Date, p.Hour is int h ? $"{h:00}:00" : null, p.RadiusKm, parsedBy);

    private static ScoreBreakdownDto Round(ScoreBreakdown b) =>
        new(Math.Round(b.G, 2), Math.Round(b.T, 2), Math.Round(b.W, 2), Math.Round(b.H, 2), Math.Round(b.P, 2));

    private static RecommendationItemDto ToDto(ScoredCandidate x)
    {
        var c = x.Candidate;
        var f = c.Forecast;
        return new RecommendationItemDto(
            c.CourtId.ToString(CultureInfo.InvariantCulture), c.VenueId.ToString(CultureInfo.InvariantCulture),
            c.VenueName, c.VenueAddress, c.VenueLat, c.VenueLng, c.CourtName, c.Sport, c.Environment,
            DateOnly.FromDateTime(c.StartAt.DateTime), c.Hour, c.StartAt, c.StartAt.AddHours(1),
            c.DistanceKm, c.Price, c.IsVip, Math.Round(x.Score, 3), Round(x.Breakdown),
            new RecommendationWeatherDto(x.Weather.ToString().ToLowerInvariant(), f?.RainProb, f?.TempC, f?.WindKmh, f?.UvIndex),
            x.Reason, x.Warning);
    }
}
