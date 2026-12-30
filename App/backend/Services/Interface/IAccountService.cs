using DatSan.Api.DTOs;

namespace DatSan.Api.Services.Interface;

public interface IAccountService
{
    Task<ProfileDto> GetProfileAsync(long userId, CancellationToken cancellationToken);
    Task<ProfileDto> UpdateProfileAsync(long userId, UpdateProfileRequest request, CancellationToken cancellationToken);

    /// <summary>Đổi mật khẩu và trả phiên mới cho thiết bị đang dùng; mọi token cũ hết hiệu lực.</summary>
    Task<AuthResponse> ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken);
}
