using System.Text.RegularExpressions;
using DatSan.Api.Services.Implements;

namespace DatSan.Api.ZaloChat;

/// <summary>Ý định của một tin nhắn, cùng tên nhãn với mô hình PhoBERT trong ml/nlu (nlu_common.INTENTS).</summary>
public static class ChatIntent
{
    public const string FindCourt = "find_court";
    public const string AskPrice = "ask_price";
    public const string MyBookings = "my_bookings";
    public const string CancelBooking = "cancel_booking";
    public const string FindPlayers = "find_players";
    public const string AskWeather = "ask_weather";
    public const string Greeting = "greeting";
    public const string Reset = "reset";
    public const string OutOfScope = "out_of_scope";

    public static readonly string[] All =
        [FindCourt, AskPrice, MyBookings, CancelBooking, FindPlayers, AskWeather, Greeting, Reset, OutOfScope];
}

/// <summary>
/// Luật từ khóa dự phòng khi chưa chạy mô hình PhoBERT (hoặc mô hình lỗi/không chắc): chỉ nhận ra
/// môn không hỗ trợ và câu hỏi thời tiết; các ý định khác coi như tìm sân như trước.
/// </summary>
public static class ChatIntentRules
{
    // Khóa đã bỏ dấu -> tên hiển thị. Xét cụm dài trước để "bong da mini" không bị bắt thành "bong da".
    private static readonly (string Key, string Name)[] OtherSports =
    [
        ("bong da mini", "bóng đá mini"), ("bong da", "bóng đá"), ("da banh", "bóng đá"), ("da bong", "bóng đá"),
        ("futsal", "futsal"), ("bong chuyen", "bóng chuyền"), ("bong ro", "bóng rổ"), ("golf", "golf"),
        ("squash", "squash"), ("bi a", "bi-a"), ("bida", "bi-a"), ("ho boi", "bơi"), ("di boi", "bơi"),
    ];

    private static readonly string[] WeatherPhrases =
    [
        "thoi tiet", "du bao", "troi mua", "co mua khong", "co mua ko", "mua to", "mua lon", "troi nang", "nang nong",
        "nang gat", "gio to", "gio manh", "trong nha hay ngoai troi", "ngoai troi hay trong nha", "mai che hay",
        "hay mai che", "nen danh san nao", "nen choi san nao", "nen dat san nao", "nen chon san nao", "nen chon loai san",
        "nen book san nao", "san nao hop", "co nong khong", "troi dep khong",
    ];

    /// <summary>Tên môn Sun Sport không có (bóng đá, bóng chuyền...) nếu câu nhắc tới; không có thì null.</summary>
    public static string? UnsupportedSport(string text)
    {
        var s = Pad(text);
        foreach (var (key, name) in OtherSports)
            if (s.Contains(" " + key + " ", StringComparison.Ordinal)) return name;
        return null;
    }

    /// <summary>Hỏi thời tiết hoặc hỏi nên chọn sân trong nhà / mái che / ngoài trời.</summary>
    public static bool AsksWeather(string text)
    {
        var lower = text.Normalize(System.Text.NormalizationForm.FormC).ToLowerInvariant();
        // "mưa"/"nắng" còn dấu thì chắc chắn; bỏ dấu thì "mua" trùng với "mua" (mua đồ) nên chỉ nhận cụm rõ nghĩa.
        if (lower.Contains("mưa") || lower.Contains("nắng") || lower.Contains("thời tiết")) return true;
        var s = Pad(text);
        return WeatherPhrases.Any(p => s.Contains(" " + p + " ", StringComparison.Ordinal));
    }

    /// <summary>Đoán ý định bằng từ khóa (chỉ phân biệt hỏi thời tiết; còn lại là tìm sân).</summary>
    public static string GuessIntent(string text) => AsksWeather(text) ? ChatIntent.AskWeather : ChatIntent.FindCourt;

    private static string Pad(string text) => " " + NonWord.Replace(VenueCards.Fold(text), " ").Trim() + " ";

    private static readonly Regex NonWord = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);
}
