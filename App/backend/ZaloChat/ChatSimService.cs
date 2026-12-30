using DatSan.Api.Config;
using DatSan.Api.Recommendation;
using DatSan.Api.Utils;
using Microsoft.Extensions.Options;

namespace DatSan.Api.ZaloChat;

public sealed record ChatReply(
    ChatStep Step, string Text, ChatState State, ChatLaunchContext? Launch, string? LaunchUrl, string? ParsedBy,
    string Intent = ChatIntent.FindCourt);

public interface IChatSimService
{
    Task<ChatReply> HandleTextAsync(string senderId, string text, CancellationToken cancellationToken);
}

/// <summary>
/// "Bộ não" của OA. Hiểu tin nhắn theo thứ tự: mô hình PhoBERT tự huấn luyện (nếu đã chạy serve.py) →
/// Gemini (nếu đã cấu hình) → bộ đọc từ khóa. Sau đó định tuyến theo ý định: môn không hỗ trợ thì từ chối khéo,
/// hỏi thời tiết thì tư vấn sân trong nhà / mái che / ngoài trời, còn lại gộp với các tin trước, hỏi tiếp phần
/// còn thiếu, đủ thì tạo mã ngữ cảnh và link mở Mini App.
/// </summary>
public sealed class ChatSimService(
    IChatContextStore store, IQueryTextParser llm, INluClient nlu, IWeatherAdvisor weather,
    IOptionsMonitor<ZaloOptions> options, TimeProvider clock, ILogger<ChatSimService> logger) : IChatSimService
{
    private sealed record Understanding(ParsedQuery Parsed, string Intent, bool AnyTime, string? OtherSport, string ParsedBy);

    public async Task<ChatReply> HandleTextAsync(string senderId, string text, CancellationToken cancellationToken)
    {
        if (ChatConversation.IsReset(text))
            return Reset(senderId, null);

        var now = clock.GetUtcNow();
        var u = await UnderstandAsync(text, VietnamTime.ToLocal(now), cancellationToken);
        if (u.Intent == ChatIntent.Reset)
            return Reset(senderId, u);

        var previous = store.GetConversation(senderId);
        var state = ChatConversation.Merge(previous, u.Parsed, text, u.AnyTime);
        var hasInfo = u.Parsed is not { Sport: null, Date: null, Hour: null, RadiusKm: null } || u.AnyTime;

        // 1. Môn Sun Sport không có (bóng đá, bóng chuyền...): giữ ngày giờ khách đã nói, hỏi lại môn.
        if (u.OtherSport is not null && u.Parsed.Sport is null
            && u.Intent is ChatIntent.FindCourt or ChatIntent.AskPrice or ChatIntent.FindPlayers or ChatIntent.OutOfScope)
        {
            store.SaveConversation(senderId, state);
            return new ChatReply(ChatStep.UnsupportedSport, ChatConversation.UnsupportedSportText(u.OtherSport, state),
                state, null, null, u.ParsedBy, u.Intent);
        }

        // 2. Hỏi thời tiết / nên chọn sân nào: tư vấn theo dự báo, đủ thông tin thì gửi kèm link Mini App.
        if (u.Intent == ChatIntent.AskWeather)
        {
            store.SaveConversation(senderId, state);
            var advice = await weather.AdviseAsync(state.Sport, state.Date, state.Hour, now, cancellationToken);
            var (launch, url) = ChatConversation.NextStep(state) == ChatStep.Ready ? Launch(senderId, state, now) : (null, null);
            var tail = launch is not null
                ? url is not null
                    ? $" Bấm \"Mở Sun Sport\" để xem sân còn trống: {ChatConversation.Summary(state)}."
                    : " (Chưa cấu hình Zalo:MiniAppLaunchUrl nên chưa tạo được link Mini App.)"
                : state.Sport is null
                    ? " Bạn muốn chơi môn gì (tennis, pickleball, cầu lông, bóng bàn) để mình tìm sân trống phù hợp?"
                    : " Nhắn ngày giờ muốn chơi, mình tìm sân trống giúp bạn.";
            return new ChatReply(ChatStep.Weather, advice.Text + tail, state, launch, url, u.ParsedBy, u.Intent);
        }

        // 3. Các ý định chỉ mô hình PhoBERT phân biệt được.
        if (u.Intent == ChatIntent.Greeting && !hasInfo && !previous.IsEmpty)
            return new ChatReply(ChatStep.Greeting, "Không có gì ạ. Cần đổi môn, ngày giờ hay tìm sân khác thì bạn cứ nhắn nhé.",
                previous, null, null, u.ParsedBy, u.Intent);
        if (u.Intent == ChatIntent.OutOfScope && !hasInfo)
            return new ChatReply(ChatStep.OutOfScope, ChatConversation.OutOfScopeText, previous, null, null, u.ParsedBy, u.Intent);
        if (u.Intent is ChatIntent.MyBookings or ChatIntent.CancelBooking
            || (u.Intent is ChatIntent.AskPrice or ChatIntent.FindPlayers && ChatConversation.NextStep(state) != ChatStep.Ready))
        {
            if (hasInfo) store.SaveConversation(senderId, state);
            return new ChatReply(ChatStep.Info, ChatConversation.InfoText(u.Intent), hasInfo ? state : previous, null, null,
                u.ParsedBy, u.Intent);
        }

        // 4. Tìm sân (và chào hỏi, hỏi giá khi đã đủ thông tin): luồng hỏi tiếp như trước.
        store.SaveConversation(senderId, state);
        var step = ChatConversation.NextStep(state);
        ChatLaunchContext? ctx = null;
        string? link = null;
        if (step == ChatStep.Ready) (ctx, link) = Launch(senderId, state, now);
        return new ChatReply(step, ChatConversation.ReplyText(step, state, link is not null), state, ctx, link, u.ParsedBy, u.Intent);
    }

    private ChatReply Reset(string senderId, Understanding? u)
    {
        store.ClearConversation(senderId);
        return new ChatReply(ChatStep.Reset, ChatConversation.ReplyText(ChatStep.Reset, ChatState.Empty, false),
            ChatState.Empty, null, null, u?.ParsedBy, ChatIntent.Reset);
    }

    private (ChatLaunchContext Launch, string? Url) Launch(string senderId, ChatState state, DateTimeOffset now)
    {
        var launch = store.CreateLaunch(senderId, state, now);
        return (launch, ChatConversation.BuildLaunchUrl(options.CurrentValue.MiniAppLaunchUrl, launch.Token));
    }

    private async Task<Understanding> UnderstandAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken)
    {
        if (nlu.IsConfigured)
        {
            try
            {
                var r = await nlu.ParseAsync(text, localNow, cancellationToken);
                // Mô hình không chắc về ý định: đoán ý định bằng từ khóa nhưng vẫn dùng các cụm mô hình đã bắt.
                var intent = r.Confidence >= nlu.MinConfidence ? r.Intent : ChatIntentRules.GuessIntent(text);
                // Tên môn lấy từ danh sách có dấu nếu khớp (mô hình có thể chỉ bắt được một phần cụm như "bóng").
                return new Understanding(r.Query, intent, r.AnyTime, ChatIntentRules.UnsupportedSport(text) ?? r.OtherSport, "phobert");
            }
            catch (QueryParseException error)
            {
                logger.LogWarning(error, "PhoBERT không trả lời được tin nhắn OA; dùng bộ đọc dự phòng.");
            }
        }

        var (parsed, parsedBy) = await ParseSlotsAsync(text, localNow, cancellationToken);
        return new Understanding(parsed, ChatIntentRules.GuessIntent(text), false, ChatIntentRules.UnsupportedSport(text), parsedBy);
    }

    private async Task<(ParsedQuery Parsed, string ParsedBy)> ParseSlotsAsync(string text, DateTimeOffset localNow, CancellationToken cancellationToken)
    {
        if (llm.IsConfigured)
        {
            try
            {
                return (await llm.ParseAsync(text, localNow, cancellationToken), "gemini");
            }
            catch (QueryParseException error)
            {
                logger.LogWarning(error, "Gemini không hiểu được tin nhắn OA; dùng bộ đọc từ khóa.");
            }
        }
        return (KeywordQueryParser.Parse(text, localNow), "keywords");
    }
}
