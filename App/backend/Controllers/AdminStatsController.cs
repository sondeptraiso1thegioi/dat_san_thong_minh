using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Thống kê lưu lượng đặt sân cho admin (F13).</summary>
[ApiController]
[Route("api/admin/stats")]
[Authorize(Roles = "admin")]
public sealed class AdminStatsController(IAdminStatsService stats) : ControllerBase
{
    /// <summary>
    /// from/to = yyyy-MM-dd (giờ Việt Nam), mặc định 30 ngày gần nhất. Trả cùng lúc các cách gom theo ngày, khung giờ,
    /// cụm sân và môn (tài liệu thiết kế dùng tham số group_by; gộp một lần gọi để màn hình chỉ tải một lần).
    /// </summary>
    [HttpGet("traffic")]
    public async Task<ActionResult<ApiResponse<AdminStatsResponse>>> Traffic(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminStatsResponse>(await stats.GetTrafficAsync(from, to, cancellationToken)));
}
