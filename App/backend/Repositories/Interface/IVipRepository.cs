using DatSan.Api.Models;

namespace DatSan.Api.Repositories.Interface;

public sealed record VipVenueInfo(long Id, string Name, string Status);

public sealed record VipPurchaseRow(
    long SubscriptionId, string PlanName, int DurationDays, string Status, DateTimeOffset? StartAt, DateTimeOffset? EndAt,
    DateTimeOffset CreatedAt, long? Amount, string? PaymentStatus);

public sealed record VipPaymentRow(
    long PaymentId, long OwnerId, string PaymentStatus, string SubscriptionStatus, DateTimeOffset? StartAt, DateTimeOffset? EndAt);

/// <summary>Payment VIP và lượt mua của nó đã khóa trong một transaction (khóa cụm sân trước). Dispose mà chưa Commit thì rollback.</summary>
public interface IVipCallbackScope : IAsyncDisposable
{
    Payment Payment { get; }
    VipSubscription Subscription { get; }
    int DurationDays { get; }
    /// <summary>end_at xa nhất trong các gói active khác của cùng cụm sân (null nếu không có).</summary>
    DateTimeOffset? LatestActiveEnd { get; }
    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IVipRepository
{
    /// <summary>Cụm sân của đúng chủ sân này; null nếu không có hoặc của người khác.</summary>
    Task<VipVenueInfo?> GetOwnedVenueAsync(long venueId, long ownerId, CancellationToken cancellationToken);

    /// <summary>Gói VIP, sắp theo thời hạn rồi giá. activeOnly: chỉ gói đang bán.</summary>
    Task<IReadOnlyList<VipPlan>> GetPlansAsync(bool activeOnly, CancellationToken cancellationToken);

    /// <summary>Gói theo id (được theo dõi thay đổi để admin sửa).</summary>
    Task<VipPlan?> FindPlanAsync(long planId, CancellationToken cancellationToken);

    Task AddPlanAsync(VipPlan plan, CancellationToken cancellationToken);

    /// <summary>Các lượt mua gần nhất của cụm sân, mới nhất trước, kèm payment mới nhất của mỗi lượt.</summary>
    Task<IReadOnlyList<VipPurchaseRow>> GetPurchasesAsync(long venueId, int limit, CancellationToken cancellationToken);

    /// <summary>end_at xa nhất của các gói active của cụm sân.</summary>
    Task<DateTimeOffset?> GetLatestActiveEndAsync(long venueId, CancellationToken cancellationToken);

    /// <summary>Tạo lượt mua 'pending' và payment 'pending' (type 'vip') trong một transaction.</summary>
    Task<(VipSubscription Subscription, Payment Payment)> CreatePurchaseAsync(
        long venueId, VipPlan plan, string orderId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<VipPaymentRow?> GetPaymentAsync(long paymentId, CancellationToken cancellationToken);

    /// <summary>Khóa cụm sân → payment → lượt mua theo mã đơn; null nếu không phải đơn VIP.</summary>
    Task<IVipCallbackScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken);

    /// <summary>active đã qua end_at → expired. Trả số dòng đổi.</summary>
    Task<int> ExpireEndedAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>pending tạo trước createdBefore (chưa thanh toán) → cancelled. Trả số dòng đổi.</summary>
    Task<int> CancelStalePendingAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
