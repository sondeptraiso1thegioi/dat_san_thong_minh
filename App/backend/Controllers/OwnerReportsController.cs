using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using DatSan.Api.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Lịch đặt sân và doanh thu của chủ sân (F09, F10). Chỉ đọc; mọi dữ liệu lọc theo chủ sân đang đăng nhập.</summary>
[ApiController]
[Route("api/owner")]
[Authorize(Roles = "owner")]
public sealed class OwnerReportsController(IOwnerReportService reports) : ControllerBase
{
    /// <summary>date = yyyy-MM-dd theo giờ Việt Nam; bỏ trống venueId để lấy cụm sân đã duyệt đầu tiên.</summary>
    [HttpGet("bookings/schedule")]
    public async Task<ActionResult<ApiResponse<OwnerScheduleResponse>>> Schedule(
        [FromQuery] long? venueId, [FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<OwnerScheduleResponse>(await reports.GetScheduleAsync(User.GetUserId(), venueId, date, cancellationToken)));

    [HttpGet("bookings/upcoming")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<OwnerUpcomingBookingDto>>>> Upcoming(
        [FromQuery] long? venueId, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<IReadOnlyList<OwnerUpcomingBookingDto>>(
            await reports.GetUpcomingAsync(User.GetUserId(), venueId, limit, cancellationToken)));

    /// <summary>Doanh thu theo ngày thanh toán; from/to = yyyy-MM-dd (giờ Việt Nam), mặc định 30 ngày gần nhất.</summary>
    [HttpGet("revenue")]
    public async Task<ActionResult<ApiResponse<OwnerRevenueResponse>>> Revenue(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] long? venueId, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<OwnerRevenueResponse>(await reports.GetRevenueAsync(User.GetUserId(), from, to, venueId, cancellationToken)));
}
