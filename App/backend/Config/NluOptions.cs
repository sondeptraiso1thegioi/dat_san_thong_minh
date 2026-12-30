namespace DatSan.Api.Config;

/// <summary>
/// Mô hình PhoBERT tự huấn luyện (thư mục ml/nlu, chạy bằng serve.py) để OA hiểu tin nhắn.
/// BaseUrl để trống thì OA dùng Gemini (nếu có) hoặc bộ đọc từ khóa như trước.
/// Ví dụ BaseUrl = "http://localhost:5200" khi đã chạy: uvicorn serve:app --port 5200
/// </summary>
public sealed class NluOptions
{
    public string BaseUrl { get; init; } = "";
    public int TimeoutSeconds { get; init; } = 3;
    /// <summary>Độ tin cậy ý định thấp hơn mức này thì đoán ý định bằng từ khóa (vẫn dùng các cụm mô hình bắt được).</summary>
    public double MinConfidence { get; init; } = 0.5;

    public bool IsConfigured =>
        Uri.TryCreate(BaseUrl?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
