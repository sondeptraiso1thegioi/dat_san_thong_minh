namespace DatSan.Api.Models;

// Maps existing dbo.suggestion_logs. query/shown_items/chosen_item là JSON lưu dạng chuỗi.
public sealed class SuggestionLog
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Query { get; set; } = "{}";
    public string ShownItems { get; set; } = "[]";
    public string? ChosenItem { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
