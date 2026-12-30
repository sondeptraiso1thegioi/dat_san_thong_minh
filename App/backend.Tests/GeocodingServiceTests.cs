using System.Net;
using System.Text.Json;
using DatSan.Api.Config;
using DatSan.Api.Middleware;
using DatSan.Api.Services.Implements;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DatSan.Api.Tests;

/// <summary>Tìm tọa độ theo địa chỉ — dùng HTTP handler giả, không gọi Nominatim thật.</summary>
public sealed class GeocodingServiceTests
{
    private const string NgocTruc = """
        [{"lat":"21.0012341","lon":"105.7612345","display_name":"Ngọc Trục, Đại Mỗ, Nam Từ Liêm, Hà Nội, Việt Nam","category":"highway","type":"residential","addresstype":"road"},
         {"lat":"40.7","lon":"-74.0","display_name":"Ngoài Việt Nam","category":"place","type":"city","addresstype":"city"},
         {"lat":"21.0049","lon":"105.8431","display_name":"Đại học Bách khoa Hà Nội, 1, Đại Cồ Việt, Hai Bà Trưng, Hà Nội","category":"amenity","type":"university","addresstype":"amenity"}]
        """;

    [Fact]
    public void Parse_keeps_points_in_vietnam_and_marks_street_level_results_as_approximate()
    {
        using var doc = JsonDocument.Parse(NgocTruc);
        var results = GeocodingService.Parse(doc.RootElement);

        Assert.Equal(2, results.Count);
        Assert.Equal("Ngọc Trục, Đại Mỗ, Nam Từ Liêm", results[0].Label);
        Assert.Equal(21.001234, results[0].Lat);
        Assert.True(results[0].Approximate);        // Chỉ khớp tên đường.
        Assert.False(results[1].Approximate);       // Khớp công trình.
    }

    [Theory]
    [InlineData("Số 2 Ngọc Trục, Đại Mỗ", "Ngọc Trục, Đại Mỗ")]
    [InlineData("12A/3 Xuân Thủy Cầu Giấy", "Xuân Thủy Cầu Giấy")]
    [InlineData("so 5 pho Hue", "pho Hue")]
    [InlineData("Ngõ 5 Láng Hạ", null)]               // Không bắt đầu bằng số nhà.
    [InlineData("Số 2", null)]                        // Bỏ số thì không còn gì để tìm.
    public void House_number_is_stripped_only_from_the_start(string input, string? expected)
    {
        Assert.Equal(expected, GeocodingService.WithoutHouseNumber(input));
    }

    [Fact]
    public void Throttle_waits_until_1_1_seconds_after_the_previous_call()
    {
        var last = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
        Assert.Equal(TimeSpan.FromMilliseconds(600), NominatimThrottle.WaitNeeded(last, last.AddMilliseconds(500)));
        Assert.Equal(TimeSpan.Zero, NominatimThrottle.WaitNeeded(last, last.AddSeconds(2)));
        Assert.Equal(TimeSpan.Zero, NominatimThrottle.WaitNeeded(DateTimeOffset.MinValue, last));
    }

    [Fact]
    public async Task Search_sends_identifying_user_agent_limits_to_vietnam_and_caches()
    {
        var handler = new FakeHandler(_ => (HttpStatusCode.OK, NgocTruc));
        var service = Create(handler);

        var first = await service.SearchAsync("  Ngọc   Trục ", CancellationToken.None);
        var again = await service.SearchAsync("ngọc trục", CancellationToken.None);

        Assert.Equal(2, first.Count);
        Assert.Same(first, again);                                   // Lần hai lấy từ cache.
        Assert.Single(handler.Requests);
        var request = handler.Requests[0];
        Assert.Contains("countrycodes=vn", request.Url);
        Assert.Contains("q=Ng%E1%BB%8Dc%20Tr%E1%BB%A5c", request.Url);
        Assert.Equal("SunSport-Test/1.0", request.UserAgent);
    }

    [Fact]
    public async Task No_result_with_house_number_retries_once_without_it()
    {
        var handler = new FakeHandler(url => (HttpStatusCode.OK, url.Contains("S%E1%BB%91%202") ? "[]" : NgocTruc));
        var results = await Create(handler).SearchAsync("Số 2 Ngọc Trục, Đại Mỗ", CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(2, results.Count);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("   ")]
    public async Task Too_short_query_is_rejected_without_calling_the_service(string query)
    {
        var handler = new FakeHandler(_ => (HttpStatusCode.OK, "[]"));
        var error = await Assert.ThrowsAsync<ApiException>(() => Create(handler).SearchAsync(query, CancellationToken.None));
        Assert.Equal(400, error.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Rate_limited_by_nominatim_becomes_503()
    {
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Create(new FakeHandler(_ => (HttpStatusCode.TooManyRequests, ""))).SearchAsync("Láng Hạ", CancellationToken.None));
        Assert.Equal(("GEOCODE_UNAVAILABLE", 503), (error.Code, error.StatusCode));
    }

    private static GeocodingService Create(FakeHandler handler) => new(
        new HttpClient(handler), Options.Create(new GeocodingOptions { BaseUrl = "https://nominatim.test", UserAgent = "SunSport-Test/1.0" }),
        new MemoryCache(new MemoryCacheOptions()), new NominatimThrottle(TimeProvider.System), NullLogger<GeocodingService>.Instance);

    private sealed class FakeHandler(Func<string, (HttpStatusCode Status, string Body)> respond) : HttpMessageHandler
    {
        public List<(string Url, string? UserAgent)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add((url, request.Headers.UserAgent.ToString()));
            var (status, body) = respond(url);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
