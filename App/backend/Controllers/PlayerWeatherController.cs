using System.Globalization;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Cảnh báo thời tiết cho đơn sân ngoài trời và đổi sân một chạm sang sân có mái che / trong nhà.</summary>
[ApiController]
[Route("api/player/bookings/{bookingId:long}")]
[Authorize(Roles = "player")]
public sealed class PlayerWeatherController(IWeatherAlertService service) : ControllerBase
{
    /// <summary>data = null khi đơn không ở sân ngoài trời, đã qua giờ chơi hoặc ngoài 7 ngày dự báo.</summary>
    [HttpGet("weather")]
    public async Task<ActionResult<ApiResponse<WeatherAlertDto?>>> Weather(long bookingId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<WeatherAlertDto?>(await service.GetAlertAsync(User.GetUserId(), bookingId, cancellationToken)));

    /// <summary>Banner Trang chủ: đơn sân ngoài trời trong 3 ngày tới gặp mưa / nắng nóng / gió mạnh (tối đa 3).</summary>
    [HttpGet("/api/player/weather-alerts")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PlayerWeatherAlertDto>>>> MyAlerts(CancellationToken cancellationToken) =>
        Ok(new ApiResponse<IReadOnlyList<PlayerWeatherAlertDto>>(await service.GetMyAlertsAsync(User.GetUserId(), cancellationToken)));

    [HttpPost("switch-court")]
    public async Task<ActionResult<ApiResponse<BookingDetailDto>>> SwitchCourt(
        long bookingId, SwitchCourtRequest request, CancellationToken cancellationToken)
    {
        if (!long.TryParse(request.CourtId, NumberStyles.None, CultureInfo.InvariantCulture, out var courtId) || courtId <= 0)
            throw new ApiException(400, "INVALID_COURT", "Sân muốn đổi sang không hợp lệ.");
        return Ok(new ApiResponse<BookingDetailDto>(
            await service.SwitchCourtAsync(User.GetUserId(), bookingId, courtId, cancellationToken)));
    }
}
