namespace DatSan.Api.DTOs;

public sealed record VipPlanDto(string Id, string Name, int DurationDays, long Price, bool IsActive);

/// <summary>Admin tạo hoặc sửa gói VIP.</summary>
public sealed class VipPlanInput
{
    public string? Name { get; init; }
    public int DurationDays { get; init; }
    public long Price { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>Chủ sân chọn gói để mua cho một cụm sân.</summary>
public sealed class VipPurchaseRequest
{
    public string? PlanId { get; init; }
}

/// <summary>
/// Một lượt mua VIP. Status: pending (chờ thanh toán) | active | expired | cancelled.
/// active có StartAt ở tương lai = đã mua nối tiếp, chưa tới lượt.
/// </summary>
public sealed record OwnerVipPurchaseDto(
    string SubscriptionId, string PlanName, int DurationDays, long? Amount, string Status, string? PaymentStatus,
    DateTimeOffset? StartAt, DateTimeOffset? EndAt, DateTimeOffset CreatedAt);

/// <summary>
/// Tình trạng VIP của một cụm sân. ActiveUntil: hết hạn gói đang chạy (null = không VIP lúc này);
/// PaidUntil: hết hạn của gói xa nhất đã thanh toán (tính cả gói nối tiếp).
/// </summary>
public sealed record OwnerVipOverviewDto(
    string VenueId, string VenueName, string VenueStatus, bool CanBuy, DateTimeOffset? ActiveUntil, DateTimeOffset? PaidUntil,
    IReadOnlyList<VipPlanDto> Plans, IReadOnlyList<OwnerVipPurchaseDto> Purchases, DateTimeOffset ServerNow);

/// <summary>Hóa đơn VIP vừa tạo ở cổng thanh toán giả lập.</summary>
public sealed record VipCheckoutResponse(
    string PaymentId, string SubscriptionId, string OrderId, string BillId, long Amount, string QrUrl,
    string PlanName, int DurationDays, string VenueName, DateTimeOffset ServerNow);

/// <summary>Status: pending | paid | failed. SubscriptionStatus: pending | active | expired | cancelled.</summary>
public sealed record VipPaymentStatusDto(
    string PaymentId, string Status, string SubscriptionStatus, DateTimeOffset? StartAt, DateTimeOffset? EndAt);
