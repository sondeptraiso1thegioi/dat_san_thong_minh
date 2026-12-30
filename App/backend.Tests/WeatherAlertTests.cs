using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Recommendation;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Implements;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Cảnh báo thời tiết cho đơn sân ngoài trời và đổi sân một chạm: không gọi mạng, không cần DB.</summary>
public sealed class WeatherAlertTests
{
    // Thứ hai 30/11/2026, 10:00 giờ Việt Nam.
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 18, 0, 0, TimeSpan.FromHours(7));

    private static AlertBooking Booking(long id = 1, long userId = 7, string environment = "outdoor", string status = "confirmed",
        DateTimeOffset? start = null) =>
        new(id, userId, "An", "an@datsan.vn", status, null, 10, "Tennis 1", "tennis", environment,
            1, "Sân A", 10.77, 106.7, start ?? Start, (start ?? Start).AddHours(2));

    private static readonly CourtChoice[] Courts =
    [
        new(10, "Tennis 1", "outdoor"), new(11, "Tennis mái", "covered"), new(12, "Tennis trong nhà", "indoor"),
        new(13, "Tennis trong nhà 2", "indoor"), new(14, "Tennis 2", "outdoor"),
    ];

    // ---------------------------------------------------------------- luật

    [Fact]
    public void Worst_condition_over_the_playing_hours_wins()
    {
        Assert.Equal(WeatherCondition.Rain, WeatherAlertRules.Worst([WeatherCondition.Nice, WeatherCondition.Rain, WeatherCondition.Hot]));
        Assert.Equal(WeatherCondition.Windy, WeatherAlertRules.Worst([WeatherCondition.Hot, WeatherCondition.Windy]));
        Assert.Equal(WeatherCondition.Unknown, WeatherAlertRules.Worst([]));
    }

    [Fact]
    public void Alternatives_are_free_sheltered_courts_indoor_first()
    {
        var list = WeatherAlertRules.Alternatives(Courts, new HashSet<long> { 13 }, 10);
        Assert.Equal(new[] { 12L, 11L }, list.Select(c => c.Id));
    }

    [Theory]
    [InlineData(12L, 1L, "tennis", "indoor", true)]
    [InlineData(11L, 1L, "tennis", "covered", true)]
    [InlineData(14L, 1L, "tennis", "outdoor", false)]   // ngoài trời sang ngoài trời
    [InlineData(10L, 1L, "tennis", "indoor", false)]    // chính sân đang đặt
    [InlineData(12L, 2L, "tennis", "indoor", false)]    // cụm sân khác
    [InlineData(12L, 1L, "badminton", "indoor", false)] // môn khác
    public void Switch_target_rules(long targetId, long targetVenue, string sport, string environment, bool expected) =>
        Assert.Equal(expected, WeatherAlertRules.CanSwitchTo(10, 1, "tennis", targetId, targetVenue, sport, environment));

    [Fact]
    public void Hours_cover_each_playing_hour()
    {
        Assert.Equal(new[] { Start, Start.AddHours(1) }, WeatherAlertRules.Hours(Start, Start.AddHours(2)).AsEnumerable());
        Assert.Equal(WeatherCondition.Rain, WeatherAlertRules.ParseSimulated(" Rain "));
        Assert.Equal(WeatherCondition.Unknown, WeatherAlertRules.ParseSimulated(""));
    }

    // ---------------------------------------------------------------- dịch vụ

    [Fact]
    public async Task Rain_on_an_outdoor_booking_gives_an_alert_with_free_sheltered_courts()
    {
        var repo = new FakeRepo(Booking()) { Busy = [13] };
        var weather = new FakeForecast(h => h == Start.AddHours(1) ? new HourlyForecast(80, 26, 10, 0) : new HourlyForecast(10, 27, 8, 0));
        var service = Create(repo, weather);
        var alert = await service.GetAlertAsync(7, 1, default);
        Assert.NotNull(alert);
        Assert.True(alert!.Alert);
        Assert.Equal("rain", alert.Condition);
        Assert.Equal(80.0, alert.RainProb);
        Assert.Equal(new[] { "12", "11" }, alert.Options.Select(o => o.CourtId));
        Assert.Contains("đổi miễn phí", alert.Message);
        Assert.Equal(new[] { Start, Start.AddHours(1) }, weather.Hours);
    }

    [Fact]
    public async Task Nice_weather_shows_info_without_options()
    {
        var service = Create(new FakeRepo(Booking()), new FakeForecast(_ => new HourlyForecast(10, 27, 8, 2)));
        var alert = await service.GetAlertAsync(7, 1, default);
        Assert.False(alert!.Alert);
        Assert.Equal("nice", alert.Condition);
        Assert.Empty(alert.Options);
    }

    [Fact]
    public async Task No_alert_for_sheltered_past_or_cancelled_bookings_and_404_for_others()
    {
        var weather = new FakeForecast(_ => new HourlyForecast(90, 26, 10, 0));
        Assert.Null(await Create(new FakeRepo(Booking(environment: "indoor")), weather).GetAlertAsync(7, 1, default));
        Assert.Null(await Create(new FakeRepo(Booking(status: "cancelled")), weather).GetAlertAsync(7, 1, default));
        Assert.Null(await Create(new FakeRepo(Booking(start: Now.AddHours(-1))), weather).GetAlertAsync(7, 1, default));
        var error = await Assert.ThrowsAsync<ApiException>(() => Create(new FakeRepo(Booking()), weather).GetAlertAsync(99, 1, default));
        Assert.Equal(404, error.StatusCode);
    }

    [Fact]
    public async Task Simulated_weather_only_works_in_development()
    {
        var sunny = new FakeForecast(_ => new HourlyForecast(0, 27, 5, 2));
        var dev = await Create(new FakeRepo(Booking()), sunny, simulate: "rain", environment: "Development").GetAlertAsync(7, 1, default);
        Assert.True(dev!.Alert);
        Assert.True(dev.Simulated);
        var prod = await Create(new FakeRepo(Booking()), sunny, simulate: "rain", environment: "Production").GetAlertAsync(7, 1, default);
        Assert.False(prod!.Alert);
    }

    [Fact]
    public async Task Scan_emails_each_bad_weather_booking_once()
    {
        var repo = new FakeRepo(Booking(1), Booking(2, start: Start.AddHours(3)));
        // Đơn 1 (18–20h) gặp mưa, đơn 2 (21–23h) trời đẹp.
        var weather = new FakeForecast(h => h < Start.AddHours(3) ? new HourlyForecast(85, 25, 10, 0) : new HourlyForecast(5, 25, 5, 0));
        var email = new FakeEmail();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = Create(repo, weather, email: email, cache: cache);

        var first = await service.ScanAsync(default);
        Assert.Equal(2, first.Checked);
        Assert.Equal("1", Assert.Single(first.Items).BookingId);
        Assert.True(first.Items[0].Emailed);
        Assert.Single(email.Sent);
        Assert.Equal("an@datsan.vn", email.Sent[0].To);
        Assert.Contains("mưa", email.Sent[0].Subject);
        Assert.Contains("Tennis trong nhà", email.Sent[0].Text);

        var second = await Create(repo, weather, email: email, cache: cache).ScanAsync(default);
        Assert.Empty(second.Items);
        Assert.Single(email.Sent);
    }

    [Fact]
    public async Task Failed_email_is_retried_next_round()
    {
        var email = new FakeEmail { Fail = true };
        var cache = new MemoryCache(new MemoryCacheOptions());
        var weather = new FakeForecast(_ => new HourlyForecast(85, 25, 10, 0));
        var first = await Create(new FakeRepo(Booking()), weather, email: email, cache: cache).ScanAsync(default);
        Assert.Empty(first.Items);
        email.Fail = false;
        var second = await Create(new FakeRepo(Booking()), weather, email: email, cache: cache).ScanAsync(default);
        Assert.Single(second.Items);
    }

    [Fact]
    public async Task Home_banner_lists_only_my_bad_weather_bookings_nearest_first()
    {
        var repo = new FakeRepo(
            Booking(1, start: Start.AddHours(3)),          // 21h hôm nay, mưa
            Booking(2),                                    // 18h hôm nay, mưa
            Booking(3, start: Start.AddHours(26)),         // 20h mai, trời đẹp
            Booking(4, userId: 99),                        // của người khác
            Booking(5, start: Start.AddDays(4)));          // quá 3 ngày
        var weather = new FakeForecast(h => h < Start.AddHours(24) ? new HourlyForecast(85, 25, 10, 0) : new HourlyForecast(5, 25, 5, 0));
        var alerts = await Create(repo, weather).GetMyAlertsAsync(7, default);
        Assert.Equal(new[] { "2", "1" }, alerts.Select(a => a.BookingId));
        Assert.Equal("rain", alerts[0].Condition);
        Assert.Equal("Khả năng mưa 85%", alerts[0].Detail);
        Assert.Equal(3, alerts[0].Options);
    }

    [Theory]
    [InlineData(SwitchCourtResult.NotFound, 404)]
    [InlineData(SwitchCourtResult.NotSwitchable, 409)]
    [InlineData(SwitchCourtResult.InvalidCourt, 400)]
    [InlineData(SwitchCourtResult.SlotTaken, 409)]
    [InlineData(SwitchCourtResult.Busy, 409)]
    public async Task Switch_errors_are_mapped(SwitchCourtResult result, int status)
    {
        var service = Create(new FakeRepo(Booking()) { SwitchResult = result }, new FakeForecast(_ => null));
        var error = await Assert.ThrowsAsync<ApiException>(() => service.SwitchCourtAsync(7, 1, 12, default));
        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task Successful_switch_returns_the_updated_booking()
    {
        var repo = new FakeRepo(Booking());
        var result = await Create(repo, new FakeForecast(_ => null)).SwitchCourtAsync(7, 1, 12, default);
        Assert.Equal((1L, 7L, 12L), repo.LastSwitch);
        Assert.Equal("1", result.Id);
    }

    // ---------------------------------------------------------------- giả lập

    private static WeatherAlertService Create(FakeRepo repo, FakeForecast weather, string simulate = "", string environment = "Development",
        FakeEmail? email = null, IMemoryCache? cache = null) =>
        new(repo, new FakeBookings(), weather, new NoSettings(), email ?? new FakeEmail(), cache ?? new MemoryCache(new MemoryCacheOptions()),
            new StaticOptions(new WeatherAlertOptions { SimulateCondition = simulate, HoursAhead = 24 }), new FakeEnv(environment),
            new FixedClock(Now), NullLogger<WeatherAlertService>.Instance);

    private sealed class FakeRepo(params AlertBooking[] bookings) : IWeatherAlertRepository
    {
        public HashSet<long> Busy { get; init; } = [];
        public SwitchCourtResult SwitchResult { get; init; } = SwitchCourtResult.Switched;
        public (long, long, long)? LastSwitch { get; private set; }

        public Task<AlertBooking?> GetBookingAsync(long bookingId, CancellationToken cancellationToken) =>
            Task.FromResult(bookings.FirstOrDefault(b => b.BookingId == bookingId));

        public Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorAsync(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AlertBooking>>(bookings.Where(b => b.StartAt > from && b.StartAt <= to && b.Environment == "outdoor").ToList());

        public Task<IReadOnlyList<AlertBooking>> GetUpcomingOutdoorForUserAsync(long userId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AlertBooking>>(bookings.Where(b => b.UserId == userId && b.StartAt > from && b.StartAt <= to && b.Environment == "outdoor").ToList());

        public Task<IReadOnlyList<CourtChoice>> GetActiveCourtsAsync(long venueId, string sport, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CourtChoice>>(Courts);

        public Task<IReadOnlySet<long>> GetBusyCourtIdsAsync(IReadOnlyCollection<long> courtIds, DateTimeOffset start, DateTimeOffset end,
            long exceptBookingId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(Busy.Where(courtIds.Contains).ToHashSet());

        public Task<SwitchCourtResult> SwitchCourtAsync(long bookingId, long userId, long newCourtId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            LastSwitch = (bookingId, userId, newCourtId);
            return Task.FromResult(SwitchResult);
        }
    }

    private sealed class FakeForecast(Func<DateTimeOffset, HourlyForecast?> byHour) : IWeatherForecastService
    {
        public List<DateTimeOffset> Hours { get; } = [];
        public Task<IReadOnlyDictionary<(long VenueId, DateTimeOffset Hour), HourlyForecast>> GetAsync(
            IReadOnlyList<VenuePoint> venues, IReadOnlyCollection<DateTimeOffset> hours, CancellationToken cancellationToken)
        {
            Hours.AddRange(hours);
            var result = new Dictionary<(long, DateTimeOffset), HourlyForecast>();
            foreach (var v in venues)
                foreach (var h in hours)
                    if (byHour(h) is { } f) result[(v.Id, h)] = f;
            return Task.FromResult<IReadOnlyDictionary<(long, DateTimeOffset), HourlyForecast>>(result);
        }
    }

    private sealed class FakeEmail : IEmailSender
    {
        public bool Fail { get; set; }
        public List<(string To, string Subject, string Text)> Sent { get; } = [];
        public bool IsConfigured => true;
        public Task SendAsync(string toAddress, string toName, string subject, string htmlBody, string textBody, CancellationToken cancellationToken)
        {
            if (Fail) throw new EmailSendException("SMTP tắt");
            Sent.Add((toAddress, subject, textBody));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBookings : IPlayerBookingService
    {
        public Task<BookingDetailDto> GetBookingAsync(long userId, long bookingId, CancellationToken cancellationToken) =>
            Task.FromResult(new BookingDetailDto(bookingId.ToString(), "confirmed", "1", "Sân A", "", 0, 0, "Tennis trong nhà", "tennis",
                "indoor", Start, Start.AddHours(2), 2, 300000, null, null, Now, Now));
        public Task<VenueDetailResponse> GetVenueDetailAsync(long userId, long venueId, DateOnly? date, double? lat, double? lng, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDetailDto> CreateHoldAsync(long userId, CreateBookingRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDetailDto?> GetActiveHoldAsync(long userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PlayerBookingsResponse> GetBookingsAsync(long userId, string view, int page, int pageSize, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDetailDto> CancelBookingAsync(long userId, long bookingId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoSettings : ISettingRepository
    {
        public Task<string?> GetValueAsync(string key, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class StaticOptions(WeatherAlertOptions value) : IOptionsMonitor<WeatherAlertOptions>
    {
        public WeatherAlertOptions CurrentValue => value;
        public WeatherAlertOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<WeatherAlertOptions, string?> listener) => null;
    }

    private sealed class FakeEnv(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "DatSan.Api";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
