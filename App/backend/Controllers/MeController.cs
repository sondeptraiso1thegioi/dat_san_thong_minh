using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DatSan.Api.Controllers;

/// <summary>Hồ sơ và mật khẩu của chính người đang đăng nhập (mọi role).</summary>
[ApiController]
[Route("api/me")]
[Authorize(Roles = "player,owner,admin")]
public sealed class MeController(IAccountService accounts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Get(CancellationToken cancellationToken) =>
        UserId() is long id
            ? Ok(new ApiResponse<ProfileDto>(await accounts.GetProfileAsync(id, cancellationToken)))
            : InvalidSession();

    [HttpPatch]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Update(
        UpdateProfileRequest request, CancellationToken cancellationToken) =>
        UserId() is long id
            ? Ok(new ApiResponse<ProfileDto>(await accounts.UpdateProfileAsync(id, request, cancellationToken)))
            : InvalidSession();

    // Giới hạn số lần thử như đăng nhập, để không dò được mật khẩu hiện tại bằng token bị lộ.
    [HttpPost("password")]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> ChangePassword(
        ChangePasswordRequest request, CancellationToken cancellationToken) =>
        UserId() is long id
            ? Ok(new ApiResponse<AuthResponse>(await accounts.ChangePasswordAsync(id, request, cancellationToken)))
            : InvalidSession();

    private long? UserId() => long.TryParse(User.FindFirst("sub")?.Value, out var id) ? id : null;

    private UnauthorizedObjectResult InvalidSession() =>
        Unauthorized(new ApiError("Phiên đăng nhập không hợp lệ.", "UNAUTHORIZED"));
}
