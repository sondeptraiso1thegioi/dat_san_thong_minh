using System.Text.RegularExpressions;
using DatSan.Api.DTOs;
using DatSan.Api.Middleware;
using DatSan.Api.ZaloChat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Mini App mở từ link có ?ctx=&lt;mã&gt; gọi API này để lấy lại yêu cầu khách đã nhắn với OA.</summary>
[ApiController]
[Route("api/chat")]
[Authorize(Roles = "player")]
public sealed partial class ChatController(IChatContextStore store, TimeProvider clock) : ControllerBase
{
    [HttpGet("context/{token}")]
    public ActionResult<ApiResponse<ChatContextDto>> GetContext(string token)
    {
        if (!TokenPattern().IsMatch(token))
            throw new ApiException(400, "INVALID_CONTEXT", "Mã từ khung chat không hợp lệ.");
        var c = store.FindLaunch(token, clock.GetUtcNow())
            ?? throw new ApiException(404, "CONTEXT_EXPIRED",
                "Yêu cầu từ khung chat đã hết hạn hoặc không còn. Hãy nhắn lại cho Sun Sport OA để nhận link mới.");
        return Ok(new ApiResponse<ChatContextDto>(new ChatContextDto(
            c.Text, c.Sport, c.Date, c.Hour is int h ? $"{h:00}:00" : null, c.RadiusKm, c.AnyTime, c.Summary, c.CreatedAt, c.ExpiresAt)));
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{6,64}$")]
    private static partial Regex TokenPattern();
}
