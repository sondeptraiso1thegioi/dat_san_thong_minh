using System.Net;
using System.Security.Cryptography;
using System.Text;
using DatSan.Api.Config;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>
/// Quên mật khẩu bằng mã 6 số gửi qua email. Mã lưu trong bộ nhớ backend (quy ước dự án: chưa thêm bảng),
/// chỉ lưu dạng băm HMAC; hết hạn sau 10 phút, sai 5 lần thì hủy, mỗi email 60 giây mới gửi lại được.
/// Khởi động lại backend thì mã đang chờ mất hiệu lực, người dùng bấm gửi lại.
/// </summary>
public sealed class PasswordResetService(
    IUserRepository users, IAccountRepository accounts, IEmailSender email, IMemoryCache cache,
    IOptions<JwtOptions> jwt, IHostEnvironment environment, TimeProvider clock, ILogger<PasswordResetService> logger)
    : IPasswordResetService
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 5;

    public async Task<ForgotPasswordResponse> RequestCodeAsync(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var address = User.NormalizeEmail(request.Email);
        var now = clock.GetUtcNow();
        // Báo rõ email chưa đăng ký (theo yêu cầu người dùng). Màn đăng ký vốn đã báo "email đã được đăng ký",
        // nên việc này không làm lộ thêm thông tin; số lần thử vẫn bị giới hạn theo IP (rate limit "login").
        var user = await users.FindByEmailAsync(address, cancellationToken)
            ?? throw new ApiException(404, "ACCOUNT_NOT_FOUND", "Tài khoản không tồn tại trong hệ thống.");
        if (user.Status != "active")
            throw new ApiException(403, "ACCOUNT_LOCKED", "Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.");

        if (cache.TryGetValue(CooldownKey(address), out DateTimeOffset nextAllowed) && nextAllowed > now)
        {
            var wait = (int)Math.Ceiling((nextAllowed - now).TotalSeconds);
            throw new ApiException(429, "RESEND_TOO_SOON", $"Vui lòng đợi {wait} giây rồi gửi lại mã.");
        }
        cache.Set(CooldownKey(address), now + ResendCooldown, ResendCooldown);

        var code = NewCode();
        cache.Set(TicketKey(address), new ResetTicket(user.Id, Hash(address, code), now + CodeLifetime), CodeLifetime);
        await DeliverAsync(user, code, cancellationToken);
        return new ForgotPasswordResponse(
            $"Mã xác nhận 6 số đã được gửi tới {user.Email}. Mã có hiệu lực 10 phút.",
            (int)CodeLifetime.TotalSeconds, (int)ResendCooldown.TotalSeconds);
    }

    public async Task<ResetPasswordResponse> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var address = User.NormalizeEmail(request.Email);
        var code = request.Code.Trim();
        var bytes = Encoding.UTF8.GetByteCount(request.NewPassword);
        if (request.NewPassword.Length < 6 || bytes > 72)
            throw new ApiException(400, "INVALID_PASSWORD", "Mật khẩu mới từ 6 đến 72 ký tự.");

        var now = clock.GetUtcNow();
        if (!cache.TryGetValue(TicketKey(address), out ResetTicket? ticket) || ticket is null || ticket.ExpiresAt <= now)
            throw new ApiException(400, "CODE_EXPIRED", "Mã xác nhận đã hết hạn hoặc chưa được gửi. Vui lòng gửi lại mã.");

        lock (ticket)
        {
            if (ticket.Attempts >= MaxAttempts)
            {
                cache.Remove(TicketKey(address));
                throw new ApiException(429, "TOO_MANY_ATTEMPTS", "Bạn đã nhập sai quá nhiều lần. Vui lòng gửi lại mã mới.");
            }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(ticket.CodeHash), Encoding.ASCII.GetBytes(Hash(address, code))))
            {
                ticket.Attempts++;
                var left = MaxAttempts - ticket.Attempts;
                if (left <= 0) cache.Remove(TicketKey(address));
                throw left > 0
                    ? new ApiException(400, "INVALID_CODE", $"Mã xác nhận không đúng. Bạn còn {left} lần thử.")
                    : new ApiException(429, "TOO_MANY_ATTEMPTS", "Bạn đã nhập sai quá nhiều lần. Vui lòng gửi lại mã mới.");
            }
        }

        var user = await users.FindByIdAsync(ticket.UserId, cancellationToken);
        if (user is null || user.Status != "active" || User.NormalizeEmail(user.Email) != address)
        {
            cache.Remove(TicketKey(address));
            throw new ApiException(400, "CODE_EXPIRED", "Mã xác nhận không còn hiệu lực. Vui lòng gửi lại mã.");
        }
        var newHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword, 10); // Cùng cost với đăng ký.
        if (!await accounts.UpdatePasswordHashAsync(user.Id, user.PasswordHash, newHash, cancellationToken))
            throw new ApiException(409, "PASSWORD_CHANGED", "Mật khẩu vừa được đổi ở nơi khác. Vui lòng gửi lại mã.");
        cache.Remove(TicketKey(address)); // Mã chỉ dùng được một lần.
        return new ResetPasswordResponse("Đã đặt lại mật khẩu. Hãy đăng nhập bằng mật khẩu mới; các thiết bị khác đã bị đăng xuất.");
    }

    private async Task DeliverAsync(User user, string code, CancellationToken cancellationToken)
    {
        if (!email.IsConfigured)
        {
            if (environment.IsDevelopment())
            {
                // Chỉ khi chạy Development và chưa cấu hình SMTP: in mã ra cửa sổ backend để vẫn demo được.
                logger.LogWarning("Chưa cấu hình Email (SMTP). Mã đặt lại mật khẩu của {Email}: {Code}", user.Email, code);
                return;
            }
            cache.Remove(TicketKey(User.NormalizeEmail(user.Email)));
            throw new ApiException(503, "EMAIL_NOT_CONFIGURED", "Hệ thống chưa cấu hình gửi email. Vui lòng liên hệ quản trị viên.");
        }
        try
        {
            await email.SendAsync(user.Email, user.Name, $"Mã đặt lại mật khẩu Sun Sport: {code}",
                HtmlBody(user.Name, code), TextBody(user.Name, code), cancellationToken);
        }
        catch (EmailSendException)
        {
            cache.Remove(TicketKey(User.NormalizeEmail(user.Email)));
            cache.Remove(CooldownKey(User.NormalizeEmail(user.Email)));
            throw new ApiException(502, "EMAIL_SEND_FAILED", "Chưa gửi được email. Vui lòng thử lại sau ít phút.");
        }
    }

    /// <summary>Mã 6 chữ số ngẫu nhiên an toàn (000000–999999).</summary>
    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    private string Hash(string address, string code)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(jwt.Value.Key));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"pwd-reset|{address}|{code}")));
    }

    private static string TicketKey(string address) => $"pwd-reset:ticket:{address}";
    private static string CooldownKey(string address) => $"pwd-reset:cooldown:{address}";

    internal static string TextBody(string name, string code) =>
        $"Xin chào {name},\n\nMã đặt lại mật khẩu Sun Sport của bạn là: {code}\n\nMã có hiệu lực 10 phút. " +
        "Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này; mật khẩu của bạn không thay đổi.\n\nSun Sport - Cùng nhau ra sân";

    internal static string HtmlBody(string name, string code) => $"""
        <div style="font-family:Arial,Helvetica,sans-serif;background:#F6F7F2;padding:24px">
          <div style="max-width:480px;margin:0 auto;background:#ffffff;border-radius:16px;border:1px solid #E8EAE1;padding:28px">
            <div style="font-size:20px;font-weight:900;letter-spacing:1.5px;color:#203C2D">SUN SPORT</div>
            <div style="font-size:10px;letter-spacing:2px;font-weight:700;color:#2F6B3F;margin-bottom:20px">CÙNG NHAU RA SÂN</div>
            <p style="color:#203C2D;font-size:15px">Xin chào {WebUtility.HtmlEncode(name)},</p>
            <p style="color:#4B5563;font-size:14px;line-height:22px">Bạn vừa yêu cầu đặt lại mật khẩu. Nhập mã dưới đây trong ứng dụng Sun Sport:</p>
            <div style="font-size:34px;font-weight:800;letter-spacing:10px;color:#203C2D;background:#EAF0E8;border-radius:12px;padding:16px;text-align:center;margin:18px 0">{code}</div>
            <p style="color:#4B5563;font-size:13px;line-height:20px">Mã có hiệu lực <b>10 phút</b> và chỉ dùng được một lần. Nếu bạn không yêu cầu, hãy bỏ qua email này; mật khẩu của bạn không thay đổi.</p>
          </div>
        </div>
        """;

    /// <summary>Mã đang chờ của một email; chỉ giữ bản băm.</summary>
    private sealed class ResetTicket(long userId, string codeHash, DateTimeOffset expiresAt)
    {
        public long UserId { get; } = userId;
        public string CodeHash { get; } = codeHash;
        public DateTimeOffset ExpiresAt { get; } = expiresAt;
        public int Attempts { get; set; }
    }
}
