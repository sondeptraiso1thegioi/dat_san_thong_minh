using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Doanh thu của nền tảng cho admin: hoa hồng đặt sân + bán gói VIP.</summary>
[ApiController]
[Route("api/admin/revenue")]
[Authorize(Roles = "admin")]
public sealed class AdminRevenueController(IAdminRevenueService revenue) : ControllerBase
{
    /// <summary>from/to = yyyy-MM-dd (giờ Việt Nam), tính cả hai đầu; mặc định 30 ngày gần nhất.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AdminRevenueResponse>>> Get(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminRevenueResponse>(await revenue.GetRevenueAsync(from, to, cancellationToken)));
}
