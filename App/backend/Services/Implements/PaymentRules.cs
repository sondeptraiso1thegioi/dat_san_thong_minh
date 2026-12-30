using System.Globalization;

namespace DatSan.Api.Services.Implements;

public static class PaymentRules
{
    public const string SuccessCode = "00";
    /// <summary>Mã lưu vào vnp_response_code khi tiền về sau lúc giữ chỗ đã hết hạn hoặc booking đã hủy.</summary>
    public const string ExpiredCode = "EXPIRED";
    public const decimal DefaultCommissionRate = 0.08m;

    /// <summary>ai_settings.commission_rate; giá trị lỗi hoặc ngoài 0–1 thì dùng 8%.</summary>
    public static decimal ParseCommissionRate(string? value) =>
        decimal.TryParse(value?.Trim().Trim('"'), NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)
            && rate is >= 0m and <= 1m ? decimal.Round(rate, 4) : DefaultCommissionRate;

    /// <summary>Tách hoa hồng nền tảng và phần của chủ sân; làm tròn như ROUND(...) trong dữ liệu mẫu SQL.</summary>
    public static (long Commission, long Owner) Split(long amount, decimal rate)
    {
        var commission = (long)decimal.Round(amount * rate, 0, MidpointRounding.AwayFromZero);
        return (commission, amount - commission);
    }

    /// <summary>Mã đơn gửi cổng (vnp_txn_ref, UNIQUE): SS{booking}-{thời điểm}-{ngẫu nhiên}.</summary>
    public static string NewOrderId(long bookingId, DateTimeOffset now) =>
        string.Create(CultureInfo.InvariantCulture, $"SS{bookingId}-{now.UtcDateTime:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
}
