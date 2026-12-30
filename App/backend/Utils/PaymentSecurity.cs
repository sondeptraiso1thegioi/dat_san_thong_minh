using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DatSan.Api.Utils;

/// <summary>
/// Ký và kiểm tra HMAC-SHA256 giữa backend và cổng thanh toán giả lập (cùng cách làm của Cinema PaymentGateway).
/// Chuỗi ký phải giống hệt bên payment-gateway/Program.cs.
/// </summary>
public static class PaymentSecurity
{
    public static string Sign(string rawData, string secretKey)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawData))).ToLowerInvariant();
    }

    /// <summary>So sánh thời gian cố định để không lộ chữ ký qua thời gian phản hồi.</summary>
    public static bool Verify(string rawData, string? signature, string secretKey)
    {
        if (string.IsNullOrWhiteSpace(signature)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(rawData, secretKey));
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <summary>Backend → cổng khi tạo hóa đơn.</summary>
    public static string CreateBillData(string orderId, long amount) =>
        string.Create(CultureInfo.InvariantCulture, $"orderId={orderId}&amount={amount}");

    /// <summary>Cổng → backend khi báo kết quả (có cả mã kết quả để giả lập thất bại).</summary>
    public static string CallbackData(string orderId, long amount, string billId, string responseCode) =>
        string.Create(CultureInfo.InvariantCulture, $"orderId={orderId}&amount={amount}&billId={billId}&responseCode={responseCode}");
}
