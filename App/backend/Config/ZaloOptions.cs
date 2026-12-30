namespace DatSan.Api.Config;

/// <summary>
/// Kênh chat Zalo OA (đang dùng OA giả lập, xem ZaloChat/).
/// MiniAppLaunchUrl: link mở Mini App. Khi chưa phát hành thì dùng link bản đang thử mà zmp deploy in ra dưới dạng QR,
/// ví dụ https://zalo.me/s/&lt;MINI_APP_ID&gt;/?env=DEVELOPMENT&amp;version=zdev-xxxx (phần version đổi sau mỗi lần deploy).
/// Sửa appsettings.json lúc backend đang chạy thì giá trị mới có hiệu lực ngay, không cần khởi động lại.
/// </summary>
public sealed class ZaloOptions
{
    public string MiniAppLaunchUrl { get; init; } = "";
    /// <summary>Link gửi cho khách dùng được trong bao lâu.</summary>
    public int ContextLifetimeHours { get; init; } = 24;
    /// <summary>Khách im lặng quá số phút này thì cuộc trò chuyện bắt đầu lại từ đầu.</summary>
    public int ConversationMinutes { get; init; } = 30;
}
