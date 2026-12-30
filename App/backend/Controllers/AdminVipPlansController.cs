using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Admin quản lý gói VIP (UC "Quản lý gói VIP"). Không xóa gói đã bán; muốn ngừng bán thì tắt IsActive.</summary>
[ApiController]
[Route("api/admin/vip-plans")]
[Authorize(Roles = "admin")]
public sealed class AdminVipPlansController(IVipService vip) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<VipPlanDto>>>> List(CancellationToken cancellationToken) =>
        Ok(new ApiResponse<IReadOnlyList<VipPlanDto>>(await vip.ListPlansAsync(cancellationToken)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<VipPlanDto>>> Create(VipPlanInput input, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new ApiResponse<VipPlanDto>(await vip.CreatePlanAsync(input, cancellationToken)));

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ApiResponse<VipPlanDto>>> Update(long id, VipPlanInput input, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<VipPlanDto>(await vip.UpdatePlanAsync(id, input, cancellationToken)));
}
