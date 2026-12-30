using DatSan.Api.DTOs;
using DatSan.Api.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DatSan.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth, IPasswordResetService passwordReset) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> Login(
        LoginRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<AuthResponse>(await auth.LoginAsync(request, cancellationToken)));

    // Self-registration for player/owner; returns a session so the app signs in right away.
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> Register(
        RegisterRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created,
            new ApiResponse<AuthResponse>(await auth.RegisterAsync(request, cancellationToken)));

    /// <summary>Quên mật khẩu bước 1: gửi mã 6 số tới email đã đăng ký; email chưa đăng ký trả 404 ACCOUNT_NOT_FOUND.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<ForgotPasswordResponse>>> ForgotPassword(
        ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<ForgotPasswordResponse>(await passwordReset.RequestCodeAsync(request, cancellationToken)));

    /// <summary>Quên mật khẩu bước 2: nhập mã và mật khẩu mới.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<ResetPasswordResponse>>> ResetPassword(
        ResetPasswordRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<ResetPasswordResponse>(await passwordReset.ResetAsync(request, cancellationToken)));
}
