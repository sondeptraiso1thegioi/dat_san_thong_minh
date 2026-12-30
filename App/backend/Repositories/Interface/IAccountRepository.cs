namespace DatSan.Api.Repositories.Interface;

/// <summary>Ghi hồ sơ và mật khẩu của chính người đang đăng nhập (bảng users).</summary>
public interface IAccountRepository
{
    Task<bool> PhoneUsedByOtherAsync(string phone, long userId, CancellationToken cancellationToken);

    /// <summary>Trả false nếu user không còn. Ném <see cref="DuplicateUserException"/> khi trùng SĐT.</summary>
    Task<bool> UpdateProfileAsync(long userId, string name, string? phone, string? address,
        double? lat, double? lng, CancellationToken cancellationToken);

    /// <summary>Chỉ đổi khi hash trong DB vẫn là <paramref name="expectedHash"/> (chống hai lần đổi cùng lúc).</summary>
    Task<bool> UpdatePasswordHashAsync(long userId, string expectedHash, string newHash, CancellationToken cancellationToken);
}
