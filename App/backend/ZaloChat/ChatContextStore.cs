using System.Security.Cryptography;
using DatSan.Api.Config;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DatSan.Api.ZaloChat;

/// <summary>Yêu cầu khách đã nhắn với OA, gắn với một mã ngẫu nhiên để Mini App đọc lại qua ?ctx=&lt;mã&gt;.</summary>
public sealed record ChatLaunchContext(
    string Token, string SenderId, string Text, string? Sport, DateOnly? Date, int? Hour, double? RadiusKm,
    bool AnyTime, string Summary, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public interface IChatContextStore
{
    ChatState GetConversation(string senderId);
    void SaveConversation(string senderId, ChatState state);
    void ClearConversation(string senderId);
    ChatLaunchContext CreateLaunch(string senderId, ChatState state, DateTimeOffset now);
    ChatLaunchContext? FindLaunch(string token, DateTimeOffset now);
}

/// <summary>
/// Lưu trong bộ nhớ backend (quy ước dự án: chưa tạo bảng mới). Khởi động lại backend thì mất hết,
/// link đã gửi trước đó sẽ báo hết hạn. Muốn giữ lâu dài thì cần thêm bảng trong database.
/// </summary>
public sealed class MemoryChatContextStore(IMemoryCache cache, IOptionsMonitor<ZaloOptions> options) : IChatContextStore
{
    private static string ConversationKey(string senderId) => $"zalo-chat:conversation:{senderId}";
    private static string LaunchKey(string token) => $"zalo-chat:launch:{token}";

    public ChatState GetConversation(string senderId) =>
        cache.TryGetValue(ConversationKey(senderId), out ChatState? state) && state is not null ? state : ChatState.Empty;

    public void SaveConversation(string senderId, ChatState state) =>
        cache.Set(ConversationKey(senderId), state, new MemoryCacheEntryOptions
        {
            SlidingExpiration = TimeSpan.FromMinutes(Math.Clamp(options.CurrentValue.ConversationMinutes, 1, 24 * 60)),
        });

    public void ClearConversation(string senderId) => cache.Remove(ConversationKey(senderId));

    public ChatLaunchContext CreateLaunch(string senderId, ChatState state, DateTimeOffset now)
    {
        var lifetime = TimeSpan.FromHours(Math.Clamp(options.CurrentValue.ContextLifetimeHours, 1, 72));
        var token = NewToken();
        var context = new ChatLaunchContext(token, senderId, string.Join(" · ", state.Messages), state.Sport, state.Date, state.Hour,
            state.RadiusKm, state.AnyTime, ChatConversation.Summary(state), now, now + lifetime);
        cache.Set(LaunchKey(token), context, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime });
        return context;
    }

    public ChatLaunchContext? FindLaunch(string token, DateTimeOffset now) =>
        cache.TryGetValue(LaunchKey(token), out ChatLaunchContext? context) && context is not null && context.ExpiresAt > now
            ? context : null;

    /// <summary>12 byte ngẫu nhiên → 16 ký tự base64url, khớp kiểm tra [A-Za-z0-9_-]{6,64} ở Mini App.</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(12)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
