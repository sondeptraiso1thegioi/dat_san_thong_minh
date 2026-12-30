using System.Text;
using System.Text.RegularExpressions;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;

namespace DatSan.Api.Services.Implements;

/// <summary>Hồ sơ và mật khẩu của người đang đăng nhập (UC chung "Tài khoản").</summary>
public sealed class AccountService(IUserRepository users, IAccountRepository accounts, IJwtTokenService tokens) : IAccountService
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex PhonePattern = new(@"^0\d{9}$", RegexOptions.Compiled);

    public async Task<ProfileDto> GetProfileAsync(long userId, CancellationToken cancellationToken) =>
        ProfileDto.From(await LoadAsync(userId, cancellationToken));

    public async Task<ProfileDto> UpdateProfileAsync(long userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var user = await LoadAsync(userId, cancellationToken);
        var name = Whitespace.Replace(request.Name.Trim(), " ");
        if (name.Length is < 2 or > 100)
            throw Invalid("Họ tên từ 2 đến 100 ký tự.");

        var phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        // Người chơi và chủ sân đăng ký bắt buộc có SĐT (chủ sân xem SĐT người đặt, người chơi gọi chủ sân).
        if (phone is null && user.Role != "admin")
            throw Invalid("Vui lòng nhập số điện thoại.");
        if (phone is not null && !PhonePattern.IsMatch(phone))
            throw Invalid("Số điện thoại gồm 10 chữ số và bắt đầu bằng 0.");

        var address = string.IsNullOrWhiteSpace(request.Address) ? null : Whitespace.Replace(request.Address.Trim(), " ");
        if (address is { Length: > 255 })
            throw Invalid("Địa chỉ không được quá 255 ký tự.");
        if (request.Lat.HasValue != request.Lng.HasValue)
            throw Invalid("Vị trí ghim phải có cả vĩ độ và kinh độ.");
        // Cùng khung với vị trí cụm sân (OwnerVenueRules): vĩ độ 8–24, kinh độ 102–110.
        if (request.Lat is double lat && request.Lng is double lng
            && (!double.IsFinite(lat) || !double.IsFinite(lng) || lat is < 8 or > 24 || lng is < 102 or > 110))
            throw Invalid("Vị trí ghim nằm ngoài khu vực hỗ trợ (Việt Nam).");

        if (phone is not null && phone != user.Phone && await accounts.PhoneUsedByOtherAsync(phone, userId, cancellationToken))
            throw PhoneTaken();
        try
        {
            if (!await accounts.UpdateProfileAsync(userId, name, phone, address, request.Lat, request.Lng, cancellationToken))
                throw Gone();
        }
        catch (DuplicateUserException)
        {
            throw PhoneTaken();
        }

        user.Name = name;
        user.Phone = phone;
        user.Address = address;
        user.Lat = request.Lat;
        user.Lng = request.Lng;
        return ProfileDto.From(user);
    }

    public async Task<AuthResponse> ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await LoadAsync(userId, cancellationToken);
        if (!VerifySafe(request.CurrentPassword, user.PasswordHash))
            throw new ApiException(400, "WRONG_PASSWORD", "Mật khẩu hiện tại không đúng.");
        var bytes = Encoding.UTF8.GetByteCount(request.NewPassword);
        if (request.NewPassword.Length < 6 || bytes > 72)
            throw new ApiException(400, "VALIDATION_ERROR", bytes > 72
                ? "Mật khẩu mới quá dài. Vui lòng dùng mật khẩu ngắn hơn."
                : "Mật khẩu mới từ 6 đến 72 ký tự.");
        if (request.NewPassword == request.CurrentPassword)
            throw new ApiException(400, "SAME_PASSWORD", "Mật khẩu mới phải khác mật khẩu hiện tại.");

        var newHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword, 10); // Cùng cost với đăng ký.
        if (!await accounts.UpdatePasswordHashAsync(userId, user.PasswordHash, newHash, cancellationToken))
            throw new ApiException(409, "PASSWORD_CHANGED", "Mật khẩu vừa được đổi ở nơi khác. Vui lòng đăng nhập lại.");
        user.PasswordHash = newHash;
        return tokens.CreateSession(user);
    }

    private async Task<User> LoadAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken);
        return user is { Status: "active" } ? user : throw Gone();
    }

    private static bool VerifySafe(string password, string hash)
    {
        if (Encoding.UTF8.GetByteCount(password) > 72) return false;
        try { return BCrypt.Net.BCrypt.Verify(password, hash); }
        catch (Exception error) when (error is BCrypt.Net.SaltParseException or ArgumentException) { return false; }
    }

    private static ApiException Invalid(string message) => new(400, "VALIDATION_ERROR", message);
    private static ApiException PhoneTaken() => new(409, "PHONE_TAKEN", "Số điện thoại này đã được tài khoản khác sử dụng.");
    private static ApiException Gone() => new(401, "UNAUTHORIZED", "Vui lòng đăng nhập lại.");
}
