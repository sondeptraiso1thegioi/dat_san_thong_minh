using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.ZaloChat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>
/// OA giả lập: nhận tin nhắn theo đúng dạng webhook user_send_text của Zalo và trả luôn câu trả lời của OA
/// (OA thật sẽ trả 200 rồi gọi API gửi tin của Zalo). Chỉ bật khi chạy Development; trang thử ở /dev-chat.
/// Webhook thật phải kiểm tra chữ ký X-ZEvent-Signature của Zalo; bản giả lập bỏ qua bước này.
/// </summary>
[ApiController]
[Route("api/chat-sim")]
[AllowAnonymous]
public sealed class ChatSimController(IChatSimService chat, IWebHostEnvironment environment) : ControllerBase
{
    private const int MaxSenderIdLength = 64;

    [HttpPost("webhook")]
    public async Task<ActionResult<ApiResponse<ChatSimReplyDto>>> Webhook(ZaloWebhookEvent payload, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (!string.Equals(payload.EventName, "user_send_text", StringComparison.Ordinal))
            throw new ApiException(400, "UNSUPPORTED_EVENT", "OA giả lập chỉ xử lý sự kiện user_send_text.");
        var senderId = payload.Sender?.Id?.Trim();
        if (string.IsNullOrEmpty(senderId) || senderId.Length > MaxSenderIdLength)
            throw new ApiException(400, "INVALID_SENDER", "Thiếu hoặc sai sender.id.");
        var text = payload.Message?.Text?.Trim();
        if (string.IsNullOrEmpty(text))
            throw new ApiException(400, "EMPTY_MESSAGE", "Tin nhắn trống.");
        if (text.Length > ChatConversation.MaxTextLength)
            throw new ApiException(400, "TEXT_TOO_LONG", $"Tin nhắn tối đa {ChatConversation.MaxTextLength} ký tự.");

        var reply = await chat.HandleTextAsync(senderId, text, cancellationToken);
        var s = reply.State;
        return Ok(new ApiResponse<ChatSimReplyDto>(new ChatSimReplyDto(
            reply.Step.ToString(), reply.Text, reply.LaunchUrl, reply.Launch?.Token, reply.Launch?.ExpiresAt,
            new ChatUnderstoodDto(s.Sport, s.Date, s.Hour is int h ? $"{h:00}:00" : null, s.RadiusKm, s.AnyTime, ChatConversation.Summary(s)),
            reply.ParsedBy, ZaloSendMessage(senderId, reply), reply.Intent)));
    }

    /// <summary>Minh họa thân yêu cầu gửi tin tư vấn kèm nút mở link của Zalo OA (dạng theo tài liệu OA API v3, chưa gọi thật).</summary>
    private static object ZaloSendMessage(string senderId, ChatReply reply) => reply.LaunchUrl is null
        ? new { recipient = new { user_id = senderId }, message = new { text = reply.Text } }
        : new
        {
            recipient = new { user_id = senderId },
            message = new
            {
                text = reply.Text,
                attachment = new
                {
                    type = "template",
                    payload = new { buttons = new[] { new { title = "Mở Sun Sport", type = "oa.open.url", payload = new { url = reply.LaunchUrl } } } },
                },
            },
        };
}
