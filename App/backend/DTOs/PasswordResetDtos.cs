using System.ComponentModel.DataAnnotations;

namespace DatSan.Api.DTOs;

public sealed class ForgotPasswordRequest
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
    [StringLength(150, ErrorMessage = "Email không được quá 150 ký tự.")]
    public string Email { get; init; } = "";
}

public sealed class ResetPasswordRequest
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
    [StringLength(150, ErrorMessage = "Email không được quá 150 ký tự.")]
    public string Email { get; init; } = "";

    [Required(ErrorMessage = "Vui lòng nhập mã xác nhận.")]
    [RegularExpression(@"^\s*\d{6}\s*$", ErrorMessage = "Mã xác nhận gồm 6 chữ số.")]
    public string Code { get; init; } = "";

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [StringLength(72, MinimumLength = 6, ErrorMessage = "Mật khẩu mới từ 6 đến 72 ký tự.")]
    public string NewPassword { get; init; } = "";
}

public sealed record ForgotPasswordResponse(string Message, int ExpiresInSeconds, int ResendAfterSeconds);

public sealed record ResetPasswordResponse(string Message);
