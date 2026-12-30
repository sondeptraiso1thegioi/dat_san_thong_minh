using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

[ApiController]
[Route("api/admin/settings")]
[Authorize(Roles = "admin")]
public sealed class AdminSettingsController(IAdminSettingsService settings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AdminSettingsResponse>>> Get(CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminSettingsResponse>(await settings.GetAsync(cancellationToken)));

    [HttpPut]
    public async Task<ActionResult<ApiResponse<AdminSettingsResponse>>> Save(AdminSettingsDto request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AdminSettingsResponse>(await settings.SaveAsync(request, cancellationToken)));
}
