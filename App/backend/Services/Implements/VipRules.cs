using System.Globalization;
using DatSan.Api.Middleware;

namespace DatSan.Api.Services.Implements;

/// <summary>Quy tắc gói VIP (hàm thuần, có test riêng).</summary>
public static class VipRules
{
    /// <summary>Mã đơn VIP gửi cổng thanh toán bắt đầu bằng "VIP"; mã đơn đặt sân bắt đầu bằng "SS".</summary>
    public const string OrderPrefix = "VIP";
    /// <summary>Lượt mua chưa thanh toán quá thời gian này thì job nền chuyển sang cancelled.</summary>
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);

    public const int NameMin = 2, NameMax = 50;
    public const int DurationMin = 1, DurationMax = 365;
    public const long PriceMin = 1_000, PriceMax = 50_000_000;

    public static bool IsVipOrder(string? orderId) =>
        orderId is not null && orderId.StartsWith(OrderPrefix, StringComparison.Ordinal);

    /// <summary>VIP{cụm sân}-{thời điểm}-{ngẫu nhiên}, duy nhất như vnp_txn_ref yêu cầu.</summary>
    public static string NewOrderId(long venueId, DateTimeOffset now) =>
        string.Create(CultureInfo.InvariantCulture, $"{OrderPrefix}{venueId}-{now.UtcDateTime:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}");

    /// <summary>
    /// Thời gian hiệu lực khi thanh toán xong: cụm sân đang (hoặc sẽ) có VIP tới latestEnd thì gói mới
    /// nối tiếp sau đó, không thì bắt đầu ngay.
    /// </summary>
    public static (DateTimeOffset Start, DateTimeOffset End) Period(DateTimeOffset? latestEnd, DateTimeOffset now, int durationDays)
    {
        var start = latestEnd is DateTimeOffset end && end > now ? end : now;
        return (start, start.AddDays(durationDays));
    }

    /// <summary>Kiểm tra gói admin nhập; trả tên đã cắt khoảng trắng.</summary>
    public static string ValidatePlan(string? name, int durationDays, long price)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is < NameMin or > NameMax)
            throw new ApiException(400, "INVALID_PLAN_NAME", $"Tên gói từ {NameMin} đến {NameMax} ký tự.");
        if (durationDays is < DurationMin or > DurationMax)
            throw new ApiException(400, "INVALID_PLAN_DURATION", $"Thời hạn từ {DurationMin} đến {DurationMax} ngày.");
        if (price is < PriceMin or > PriceMax)
            throw new ApiException(400, "INVALID_PLAN_PRICE", "Giá gói từ 1.000đ đến 50.000.000đ.");
        return trimmed;
    }
}
