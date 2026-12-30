using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IPasswordResetService
{
    /// <summary>Gửi mã 6 số tới email của tài khoản đang hoạt động; email chưa đăng ký trả 404 ACCOUNT_NOT_FOUND.</summary>
    Task<ForgotPasswordResponse> RequestCodeAsync(ForgotPasswordRequest request, CancellationToken cancellationToken);

    /// <summary>Kiểm tra mã rồi đặt mật khẩu mới; các phiên đăng nhập cũ hết hiệu lực.</summary>
    Task<ResetPasswordResponse> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken);
}
