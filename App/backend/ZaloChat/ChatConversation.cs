using System.Globalization;
using System.Text.RegularExpressions;
using DatSan.Api.Recommendation;
using DatSan.Api.Services.Implements;

namespace DatSan.Api.ZaloChat;

/// <summary>Những gì đã hiểu qua các tin nhắn gần đây của một khách; tin sau bổ sung hoặc sửa tin trước.</summary>
public sealed record ChatState(string? Sport, DateOnly? Date, int? Hour, double? RadiusKm, bool AnyTime, IReadOnlyList<string> Messages)
{
    public static readonly ChatState Empty = new(null, null, null, null, false, []);
    public bool IsEmpty => Sport is null && Date is null && Hour is null && RadiusKm is null && !AnyTime;
}

/// <summary>
/// Greeting: chưa hiểu gì; AskSport/AskTime: hỏi tiếp phần còn thiếu; Ready: đủ để gửi link Mini App; Reset: khách xin làm lại;
/// UnsupportedSport: khách hỏi môn Sun Sport không có; Weather: tư vấn sân theo thời tiết;
/// OutOfScope: câu ngoài phạm vi; Info: hỏi giá / xem lịch / hủy / ghép kèo (trả lời hướng dẫn).
/// </summary>
public enum ChatStep { Greeting, AskSport, AskTime, Ready, Reset, UnsupportedSport, Weather, OutOfScope, Info }

/// <summary>Luật hội thoại của OA (hàm thuần, có test riêng): gộp tin nhắn, chọn câu hỏi tiếp theo, soạn câu trả lời.</summary>
public static class ChatConversation
{
    public const int MaxMessages = 6;
    public const int MaxTextLength = RecommendationService.MaxTextLength;

    private static readonly Dictionary<string, string> SportNames = new()
    {
        ["tennis"] = "Tennis", ["pickleball"] = "Pickleball", ["badminton"] = "Cầu lông", ["table_tennis"] = "Bóng bàn",
    };

    public static bool IsReset(string text) => Has(Pad(text), " lam lai ", " bat dau lai ", " huy yeu cau ", " xoa yeu cau ", " reset ");

    /// <summary>"giờ nào cũng được", "lúc nào cũng được", "bất kỳ": khách không chọn giờ, gợi ý giờ gần nhất còn trống.</summary>
    public static bool SaysAnyTime(string text) =>
        Has(Pad(text), "gio nao cung duoc", "luc nao cung duoc", "khi nao cung duoc", "ngay nao cung duoc", " bat ky ", " bat ki ");

    public static ChatState Merge(ChatState previous, ParsedQuery parsed, string text, bool anyTime = false) => new(
        parsed.Sport ?? previous.Sport, parsed.Date ?? previous.Date, parsed.Hour ?? previous.Hour,
        parsed.RadiusKm ?? previous.RadiusKm, previous.AnyTime || anyTime || SaysAnyTime(text),
        [.. previous.Messages.TakeLast(MaxMessages - 1), text.Trim()]);

    public static ChatStep NextStep(ChatState state) =>
        state.IsEmpty ? ChatStep.Greeting
        : state.Sport is null ? ChatStep.AskSport
        : state.Date is null && state.Hour is null && !state.AnyTime ? ChatStep.AskTime
        : ChatStep.Ready;

    /// <summary>Ví dụ "Cầu lông · thứ bảy 05/12 · 19:00 · trong 3 km".</summary>
    public static string Summary(ChatState state)
    {
        var parts = new List<string>();
        if (state.Sport is not null) parts.Add(SportName(state.Sport));
        if (state.Date is DateOnly d)
            parts.Add($"{KeywordQueryParser.WeekdayName(d.DayOfWeek)} {d.ToString("dd/MM", CultureInfo.InvariantCulture)}");
        if (state.Hour is int h) parts.Add($"{h:00}:00");
        if (state.Date is null && state.Hour is null && state.AnyTime) parts.Add("giờ gần nhất còn trống");
        if (state.RadiusKm is double r) parts.Add($"trong {r.ToString("0.#", CultureInfo.GetCultureInfo("vi-VN"))} km");
        return string.Join(" · ", parts);
    }

    public static string ReplyText(ChatStep step, ChatState state, bool hasLink) => step switch
    {
        ChatStep.Reset => "Đã xóa yêu cầu cũ. Bạn muốn chơi môn gì, ngày nào, khoảng mấy giờ?",
        ChatStep.Greeting => "Chào bạn, Sun Sport có thể tìm sân trống giúp bạn. Bạn muốn chơi môn gì (tennis, pickleball, cầu lông, bóng bàn), ngày nào, khoảng mấy giờ?",
        ChatStep.AskSport => $"Mình đã ghi nhận: {Summary(state)}. Bạn muốn chơi môn gì: tennis, pickleball, cầu lông hay bóng bàn?",
        ChatStep.AskTime => $"Bạn muốn chơi {SportName(state.Sport).ToLowerInvariant()} vào ngày nào, khoảng mấy giờ? (Nếu giờ nào cũng được, nhắn \"giờ nào cũng được\".)",
        _ => hasLink
            ? $"Sun Sport hiểu bạn muốn: {Summary(state)}. Bấm \"Mở Sun Sport\" để xem các sân còn trống phù hợp nhất trong Mini App."
            : $"Sun Sport hiểu bạn muốn: {Summary(state)}. (Chưa cấu hình Zalo:MiniAppLaunchUrl nên chưa tạo được link Mini App.)",
    };

    public const string SupportedSportsText = "Tennis, Pickleball, Cầu lông và Bóng bàn";

    public static string UnsupportedSportText(string otherSport, ChatState state)
    {
        var kept = Summary(state);
        return $"Hiện Sun Sport chưa có sân {otherSport}, hệ thống mới có 4 môn: {SupportedSportsText}. "
            + "Bạn muốn chơi môn nào trong 4 môn này?"
            + (kept.Length > 0 ? $" (Mình vẫn giữ: {kept}.)" : "");
    }

    public const string OutOfScopeText =
        "Xin lỗi, mình chỉ hỗ trợ tìm và đặt sân Tennis, Pickleball, Cầu lông, Bóng bàn, và tư vấn chọn sân theo thời tiết. "
        + "Bạn muốn chơi môn gì, ngày nào, khoảng mấy giờ?";

    /// <summary>Trả lời ngắn cho các ý định chưa có luồng riêng trong chat (chỉ dùng khi mô hình PhoBERT nhận ra).</summary>
    public static string InfoText(string intent) => intent switch
    {
        ChatIntent.AskPrice => "Giá thuê tùy từng sân và khung giờ (giờ cao điểm thường cao hơn). Bạn nhắn môn và giờ muốn chơi, mình gửi link Mini App để xem giá các sân còn trống.",
        ChatIntent.MyBookings => "Bạn mở Sun Sport, vào mục Lịch đặt để xem các đơn đã đặt và trạng thái thanh toán.",
        ChatIntent.CancelBooking => "Để hủy, bạn mở Sun Sport, vào Lịch đặt, chọn đơn rồi bấm Hủy. Tiền được hoàn theo điều kiện hủy hiển thị trong đơn.",
        ChatIntent.FindPlayers => "Tính năng ghép kèo tìm người chơi cùng đang được phát triển. Bạn nhắn môn và giờ muốn chơi, mình tìm sân trống giúp bạn trước nhé.",
        _ => OutOfScopeText,
    };

    /// <summary>Gắn ?ctx=&lt;mã&gt; (hoặc &amp;ctx= khi link đã có tham số) vào link Mini App; link không hợp lệ thì null.</summary>
    public static string? BuildLaunchUrl(string? baseUrl, string token)
    {
        var value = baseUrl?.Trim();
        if (string.IsNullOrEmpty(value) || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || value.Contains('#'))
            return null;
        var separator = !value.Contains('?') ? "?" : value.EndsWith('?') || value.EndsWith('&') ? "" : "&";
        return $"{value}{separator}ctx={Uri.EscapeDataString(token)}";
    }

    public static string SportName(string? sport) => sport is null ? "" : SportNames.GetValueOrDefault(sport, sport);

    /// <summary>Bỏ dấu, bỏ dấu câu, gộp khoảng trắng và thêm khoảng trắng hai đầu để so cả cụm từ.</summary>
    private static string Pad(string text) => " " + NonWord.Replace(VenueCards.Fold(text), " ").Trim() + " ";

    private static readonly Regex NonWord = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);

    private static bool Has(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.Ordinal));
}
