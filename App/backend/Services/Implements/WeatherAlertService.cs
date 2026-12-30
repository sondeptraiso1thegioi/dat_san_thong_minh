using System.Globalization;
using System.Net;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using DatSan.Api.ZaloChat;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>
/// Cảnh báo thời tiết cho đơn sân ngoài trời và đổi sân một chạm.
/// Dự báo lấy qua <see cref="IWeatherForecastService"/> (cache weather_cache 1 giờ), ngưỡng trong ai_settings.weather_rules.
/// Đánh dấu "đã gửi email" lưu trong bộ nhớ (không tạo bảng): khởi động lại backend có thể gửi lại một lần.
/// </summary>
public sealed class WeatherAlertService(
    IWeatherAlertRepository repository, IPlayerBookingService bookings, IWeatherForecastService weather,
    ISettingRepository settings, IEmailSender email, IMemoryCache cache, IOptionsMonitor<WeatherAlertOptions> options,
    IHostEnvironment environment, TimeProvider clock, ILogger<WeatherAlertService> logger) : IWeatherAlertService
{
    public static readonly TimeSpan SentMarkerLifetime = TimeSpan.FromHours(48);
    /// <summary>Banner Trang chủ xét các đơn trong 3 ngày tới, hiện tối đa 3 đơn gần nhất.</summary>
    public const int HomeHorizonHours = 72;
    public const int HomeMaxAlerts = 3;

    private sealed record Evaluation(WeatherCondition Condition, HourlyForecast? Forecast, bool Simulated);

    public async Task<WeatherAlertDto?> GetAlertAsync(long userId, long bookingId, CancellationToken cancellationToken)
    {
        var b = await repository.GetBookingAsync(bookingId, cancellationToken);
        if (b is null || b.UserId != userId)
            throw new ApiException(404, "BOOKING_NOT_FOUND", "Không tìm thấy lượt đặt sân.");
        var now = clock.GetUtcNow();
        var active = b.Status == "confirmed" || (b.Status == "pending" && b.HoldExpiresAt > now);
        if (!active || b.StartAt <= now || b.Environment != "outdoor"
            || b.StartAt >= now.AddDays(WeatherForecastService.ForecastDays))
            return null;

        var e = await EvaluateAsync(b, cancellationToken);
        var choices = WeatherAlertRules.IsBad(e.Condition) ? await AlternativesAsync(b, now, cancellationToken) : [];
        return new WeatherAlertDto(
            WeatherAlertRules.IsBad(e.Condition), WeatherAlertRules.ConditionCode(e.Condition), WeatherAlertRules.Title(e.Condition),
            WeatherAlertRules.Message(e.Condition, e.Forecast, b, choices.Count, e.Simulated),
            Round(e.Forecast?.RainProb), Round(e.Forecast?.TempC), Round(e.Forecast?.WindKmh), Round(e.Forecast?.UvIndex), e.Simulated,
            choices.Select(c => new SwitchOptionDto(c.Id.ToString(CultureInfo.InvariantCulture), c.Name, c.Environment)).ToList());
    }

    public async Task<IReadOnlyList<PlayerWeatherAlertDto>> GetMyAlertsAsync(long userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var list = (await repository.GetUpcomingOutdoorForUserAsync(userId, now, now.AddHours(HomeHorizonHours), now, cancellationToken))
            .OrderBy(b => b.StartAt).ToList();
        var result = new List<PlayerWeatherAlertDto>();
        foreach (var b in list)
        {
            var e = await EvaluateAsync(b, cancellationToken);
            if (!WeatherAlertRules.IsBad(e.Condition)) continue;
            var choices = await AlternativesAsync(b, now, cancellationToken);
            result.Add(new PlayerWeatherAlertDto(
                b.BookingId.ToString(CultureInfo.InvariantCulture), b.VenueName, b.CourtName, b.Sport, b.StartAt,
                WeatherAlertRules.ConditionCode(e.Condition), WeatherAlertRules.Title(e.Condition),
                WeatherAlertRules.Detail(e.Condition, e.Forecast), choices.Count, e.Simulated));
            if (result.Count == HomeMaxAlerts) break;
        }
        return result;
    }

    public async Task<BookingDetailDto> SwitchCourtAsync(long userId, long bookingId, long courtId, CancellationToken cancellationToken)
    {
        var result = await repository.SwitchCourtAsync(bookingId, userId, courtId, clock.GetUtcNow(), cancellationToken);
        switch (result)
        {
            case SwitchCourtResult.NotFound:
                throw new ApiException(404, "BOOKING_NOT_FOUND", "Không tìm thấy lượt đặt sân.");
            case SwitchCourtResult.NotSwitchable:
                throw new ApiException(409, "BOOKING_NOT_SWITCHABLE", "Chỉ đổi được đơn đang giữ chỗ hoặc đã xác nhận và chưa tới giờ chơi.");
            case SwitchCourtResult.InvalidCourt:
                throw new ApiException(400, "INVALID_COURT", "Chỉ đổi được sang sân có mái che hoặc trong nhà, cùng cụm sân và cùng môn.");
            case SwitchCourtResult.SlotTaken:
                throw new ApiException(409, "SLOT_TAKEN", "Sân này vừa có người đặt khung giờ đó. Vui lòng chọn sân khác.");
            case SwitchCourtResult.Busy:
                throw new ApiException(409, "BUSY", "Hệ thống đang bận, vui lòng thử lại.");
        }
        logger.LogInformation("Booking {BookingId} đổi sang sân con {CourtId} vì thời tiết.", bookingId, courtId);
        return await bookings.GetBookingAsync(userId, bookingId, cancellationToken);
    }

    public async Task<WeatherAlertScanDto> ScanAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var hours = Math.Clamp(options.CurrentValue.HoursAhead, 1, 72);
        var list = (await repository.GetUpcomingOutdoorAsync(now, now.AddHours(hours), now, cancellationToken))
            .OrderBy(b => b.StartAt).ToList();
        var items = new List<WeatherAlertScanItemDto>();
        foreach (var b in list)
        {
            var key = $"weather-alert:{b.BookingId}:{b.CourtId}";
            if (cache.TryGetValue(key, out _)) continue; // đã báo cho đơn này (ở sân này) rồi
            var e = await EvaluateAsync(b, cancellationToken);
            if (!WeatherAlertRules.IsBad(e.Condition)) continue;
            var choices = await AlternativesAsync(b, now, cancellationToken);
            var emailed = await NotifyAsync(b, e, choices, cancellationToken);
            if (emailed is null) continue; // gửi lỗi: lượt sau thử lại
            cache.Set(key, true, SentMarkerLifetime);
            items.Add(new WeatherAlertScanItemDto(b.BookingId.ToString(CultureInfo.InvariantCulture),
                WeatherAlertRules.ConditionCode(e.Condition), emailed.Value, choices.Count));
        }
        return new WeatherAlertScanDto(list.Count, items.Count, items);
    }

    private async Task<Evaluation> EvaluateAsync(AlertBooking b, CancellationToken cancellationToken)
    {
        var simulated = environment.IsDevelopment()
            ? WeatherAlertRules.ParseSimulated(options.CurrentValue.SimulateCondition) : WeatherCondition.Unknown;
        if (simulated != WeatherCondition.Unknown)
            return new Evaluation(simulated, null, true);

        var rules = WeatherRules.Parse(await settings.GetValueAsync("weather_rules", cancellationToken));
        var hours = WeatherAlertRules.Hours(b.StartAt, b.EndAt);
        var found = await weather.GetAsync([new VenuePoint(b.VenueId, b.Lat, b.Lng)], hours, cancellationToken);
        var perHour = hours.Select(h => found.GetValueOrDefault((b.VenueId, h))).Where(f => f is not null).Select(f => f!).ToList();
        var worst = WeatherAlertRules.Worst(perHour.Select(f => WeatherScoring.Score(f, false, rules).Condition));
        // Số liệu hiển thị: giờ có điều kiện nặng nhất (vd giờ mưa), không có thì trung bình.
        var shown = perHour.FirstOrDefault(f => WeatherScoring.Score(f, false, rules).Condition == worst)
            ?? WeatherAdviceRules.Average(perHour);
        return new Evaluation(worst, shown, false);
    }

    private async Task<IReadOnlyList<CourtChoice>> AlternativesAsync(AlertBooking b, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var courts = await repository.GetActiveCourtsAsync(b.VenueId, b.Sport, cancellationToken);
        var sheltered = courts.Where(c => WeatherAlertRules.Sheltered.Contains(c.Environment) && c.Id != b.CourtId).ToList();
        if (sheltered.Count == 0) return [];
        var busy = await repository.GetBusyCourtIdsAsync(sheltered.Select(c => c.Id).ToList(), b.StartAt, b.EndAt, b.BookingId, now, cancellationToken);
        return WeatherAlertRules.Alternatives(sheltered, busy, b.CourtId);
    }

    /// <summary>true: đã gửi email; false: chưa cấu hình SMTP nên chỉ ghi log (Development); null: gửi lỗi.</summary>
    private async Task<bool?> NotifyAsync(AlertBooking b, Evaluation e, IReadOnlyList<CourtChoice> choices, CancellationToken cancellationToken)
    {
        var title = WeatherAlertRules.Title(e.Condition);
        var message = WeatherAlertRules.Message(e.Condition, e.Forecast, b, choices.Count, e.Simulated);
        var action = choices.Count > 0
            ? "Mở Sun Sport, vào Lịch đặt, chọn đơn này rồi bấm đổi sang một trong các sân: "
              + string.Join(", ", choices.Select(c => $"{c.Name} ({WeatherAdviceRules.EnvironmentName(c.Environment)})")) + "."
            : "Nếu không muốn chơi ngoài trời, bạn có thể hủy theo điều kiện hủy hiển thị trong đơn.";
        var subject = $"Sun Sport: {title.ToLowerInvariant()} ({WeatherAlertRules.When(b.StartAt)})";
        var text = $"Chào {b.UserName},\n\n{message}\n\n{action}\n\nSun Sport";
        var html = $"<p>Chào {Enc(b.UserName)},</p><p><b>{Enc(title)}</b></p><p>{Enc(message)}</p><p>{Enc(action)}</p><p>Sun Sport</p>";

        if (!email.IsConfigured)
        {
            logger.LogInformation("Cảnh báo thời tiết (chưa cấu hình SMTP nên chỉ ghi log) cho booking {BookingId} / {Email}: {Message}",
                b.BookingId, b.UserEmail, message);
            return false;
        }
        try
        {
            await email.SendAsync(b.UserEmail, b.UserName, subject, html, text, cancellationToken);
            return true;
        }
        catch (EmailSendException error)
        {
            logger.LogWarning("Chưa gửi được email cảnh báo thời tiết cho booking {BookingId}: {Message}", b.BookingId, error.Message);
            return null;
        }
    }

    private static string Enc(string s) => WebUtility.HtmlEncode(s);
    private static double? Round(double? v) => v is double d ? Math.Round(d, 1) : null;
}
