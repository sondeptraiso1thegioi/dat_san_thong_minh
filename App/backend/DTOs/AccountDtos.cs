using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DatSan.Api.Models;

namespace DatSan.Api.DTOs;

/// <summary>Hồ sơ đầy đủ cho màn Tài khoản. Bốn trường đầu giống <see cref="UserDto"/>.</summary>
public sealed record ProfileDto(
    string Id, string Name, string Email, string Role,
    string? Phone, string? Address, double? Lat, double? Lng, DateTimeOffset CreatedAt)
{
    public static ProfileDto From(User user) => new(
        user.Id.ToString(CultureInfo.InvariantCulture), user.Name, user.Email, user.Role,
        user.Phone, user.Address, user.Lat, user.Lng, user.CreatedAt);
}

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
    [StringLength(100, ErrorMessage = "Họ tên từ 2 đến 100 ký tự.")]
    public string Name { get; init; } = "";

    [StringLength(20, ErrorMessage = "Số điện thoại gồm 10 chữ số và bắt đầu bằng 0.")]
    public string? Phone { get; init; }

    [StringLength(255, ErrorMessage = "Địa chỉ không được quá 255 ký tự.")]
    public string? Address { get; init; }

    public double? Lat { get; init; }
    public double? Lng { get; init; }
}

public sealed class ChangePasswordRequest
{
    [Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại.")]
    [StringLength(128, ErrorMessage = "Mật khẩu hiện tại không đúng.")]
    public string CurrentPassword { get; init; } = "";

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [StringLength(72, MinimumLength = 6, ErrorMessage = "Mật khẩu mới từ 6 đến 72 ký tự.")]
    public string NewPassword { get; init; } = "";
}
