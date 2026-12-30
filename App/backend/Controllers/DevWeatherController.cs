using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Chỉ khi chạy Development: quét cảnh báo thời tiết ngay (không đợi job 30 phút) để demo; nút ở trang /dev-chat.</summary>
[ApiController]
[Route("api/dev/weather-alerts")]
[AllowAnonymous]
public sealed class DevWeatherController(IWeatherAlertService service, IWebHostEnvironment environment) : ControllerBase
{
    [HttpPost("scan")]
    public async Task<ActionResult<ApiResponse<WeatherAlertScanDto>>> Scan(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();
        return Ok(new ApiResponse<WeatherAlertScanDto>(await service.ScanAsync(cancellationToken)));
    }
}
