using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DatSan.Api.Controllers;

/// <summary>Tìm tọa độ theo địa chỉ để ghim nhanh trên bản đồ (form cụm sân, hồ sơ người chơi).</summary>
[ApiController]
[Route("api/geocode")]
[Authorize(Roles = "player,owner,admin")]
public sealed class GeocodeController(IGeocodingService geocoding) : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting("geocode")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<GeocodeResultDto>>>> Search([FromQuery] string? q, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<IReadOnlyList<GeocodeResultDto>>(await geocoding.SearchAsync(q ?? "", cancellationToken)));
}
