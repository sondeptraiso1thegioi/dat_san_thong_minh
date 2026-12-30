using System.Security.Cryptography;
using System.Text;

namespace DatSan.Api.Utils;

/// <summary>
/// Dấu vân tay ngắn của password_hash, nhúng vào JWT (claim "pwd"). Mỗi request backend so lại với
/// password_hash hiện tại trong DB, nên đổi mật khẩu làm mọi token cũ hết hiệu lực mà không cần thêm cột.
/// Dùng HMAC với khóa JWT để token (đọc được bằng base64) không để lộ gì về hash.
/// </summary>
public static class PasswordStamp
{
    public const string ClaimType = "pwd";

    public static string Of(string passwordHash, string signingKey)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Encoding.UTF8.GetBytes(passwordHash));
        return Convert.ToBase64String(mac, 0, 16).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool Matches(string? claim, string passwordHash, string signingKey) =>
        claim is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(claim), Encoding.UTF8.GetBytes(Of(passwordHash, signingKey)));
}
