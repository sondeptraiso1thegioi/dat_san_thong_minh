using System.Text.Json.Serialization;

namespace DatSan.Api.DTOs;

/// <summary>
/// Sự kiện webhook Zalo OA khi khách gửi tin chữ (event_name = user_send_text). Giữ đúng tên trường snake_case
/// như Zalo gửi, để sau này nối OA thật chỉ cần đổi chỗ nhận chứ không đổi dữ liệu.
/// </summary>
public sealed class ZaloWebhookEvent
{
    [JsonPropertyName("app_id")] public string? AppId { get; init; }
    [JsonPropertyName("event_name")] public string? EventName { get; init; }
    [JsonPropertyName("sender")] public ZaloWebhookUser? Sender { get; init; }
    [JsonPropertyName("recipient")] public ZaloWebhookUser? Recipient { get; init; }
    [JsonPropertyName("message")] public ZaloWebhookMessage? Message { get; init; }
}

public sealed class ZaloWebhookUser
{
    [JsonPropertyName("id")] public string? Id { get; init; }
}

public sealed class ZaloWebhookMessage
{
    [JsonPropertyName("msg_id")] public string? MsgId { get; init; }
    [JsonPropertyName("text")] public string? Text { get; init; }
}

/// <summary>Những gì OA đã hiểu sau tin nhắn này (gộp cả các tin trước).</summary>
public sealed record ChatUnderstoodDto(string? Sport, DateOnly? Date, string? Time, double? RadiusKm, bool AnyTime, string Summary);

/// <summary>
/// Trả lời của OA giả lập. ZaloSendMessage: thân yêu cầu mà backend sẽ gửi tới API gửi tin của Zalo OA nếu là OA thật
/// (chỉ để minh họa trên trang chat giả lập; backend không gọi Zalo).
/// </summary>
public sealed record ChatSimReplyDto(
    string Step, string Text, string? LaunchUrl, string? ContextToken, DateTimeOffset? ExpiresAt,
    ChatUnderstoodDto Understood, string? ParsedBy, object ZaloSendMessage, string Intent);

/// <summary>Ngữ cảnh Mini App đọc lại theo mã ?ctx=.</summary>
public sealed record ChatContextDto(
    string Text, string? Sport, DateOnly? Date, string? Time, double? RadiusKm, bool AnyTime, string Summary,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
