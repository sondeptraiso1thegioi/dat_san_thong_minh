namespace DatSan.Api.Config;

/// <summary>
/// SMTP dùng gửi mã quên mật khẩu. UserName/Password là bí mật: chỉ điền trong appsettings.Local.json (bị ignore).
/// Ví dụ Gmail: Host smtp.gmail.com, Port 587, EnableSsl true, Password = "Mật khẩu ứng dụng" 16 ký tự của Google.
/// </summary>
public sealed class EmailOptions
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    public bool EnableSsl { get; init; } = true;
    public string UserName { get; init; } = "";
    public string Password { get; init; } = "";
    /// <summary>Địa chỉ người gửi; để trống thì dùng UserName.</summary>
    public string FromAddress { get; init; } = "";
    public string FromName { get; init; } = "Sun Sport";
    public int TimeoutSeconds { get; init; } = 15;

    public string Sender => string.IsNullOrWhiteSpace(FromAddress) ? UserName.Trim() : FromAddress.Trim();

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && Port is > 0 and < 65536
        && !string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password)
        && !string.IsNullOrWhiteSpace(Sender) && !Password.Contains('<'); // Còn chỗ trống mẫu "<...>" thì coi như chưa cấu hình.
}
