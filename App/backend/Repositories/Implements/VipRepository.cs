using DatSan.Api.Data;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DatSan.Api.Repositories.Implements;

public sealed class VipRepository(AppDbContext db) : IVipRepository
{
    public Task<VipVenueInfo?> GetOwnedVenueAsync(long venueId, long ownerId, CancellationToken cancellationToken) =>
        db.Venues.AsNoTracking()
            .Where(v => v.Id == venueId && v.OwnerId == ownerId)
            .Select(v => new VipVenueInfo(v.Id, v.Name, v.Status))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<VipPlan>> GetPlansAsync(bool activeOnly, CancellationToken cancellationToken) =>
        await db.VipPlans.AsNoTracking()
            .Where(p => !activeOnly || p.IsActive)
            .OrderBy(p => p.DurationDays).ThenBy(p => p.Price).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public Task<VipPlan?> FindPlanAsync(long planId, CancellationToken cancellationToken) =>
        db.VipPlans.SingleOrDefaultAsync(p => p.Id == planId, cancellationToken);

    public async Task AddPlanAsync(VipPlan plan, CancellationToken cancellationToken)
    {
        db.VipPlans.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VipPurchaseRow>> GetPurchasesAsync(long venueId, int limit, CancellationToken cancellationToken)
    {
        var subscriptions = await (from s in db.VipSubscriptions.AsNoTracking()
                                   join p in db.VipPlans on s.PlanId equals p.Id
                                   where s.VenueId == venueId
                                   orderby s.CreatedAt descending, s.Id descending
                                   select new { s.Id, PlanName = p.Name, p.DurationDays, s.Status, s.StartAt, s.EndAt, s.CreatedAt })
            .Take(limit)
            .ToListAsync(cancellationToken);
        var ids = subscriptions.Select(s => (long?)s.Id).ToList();
        var payments = (await db.Payments.AsNoTracking()
                .Where(p => p.Type == "vip" && ids.Contains(p.VipSubscriptionId))
                .Select(p => new { p.Id, p.VipSubscriptionId, p.Amount, p.Status })
                .ToListAsync(cancellationToken))
            .GroupBy(p => p.VipSubscriptionId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Id).First());
        return subscriptions.Select(s =>
        {
            var payment = payments.GetValueOrDefault(s.Id);
            return new VipPurchaseRow(s.Id, s.PlanName, s.DurationDays, s.Status, s.StartAt, s.EndAt, s.CreatedAt,
                payment?.Amount, payment?.Status);
        }).ToList();
    }

    public Task<DateTimeOffset?> GetLatestActiveEndAsync(long venueId, CancellationToken cancellationToken) =>
        db.VipSubscriptions.AsNoTracking()
            .Where(s => s.VenueId == venueId && s.Status == "active")
            .MaxAsync(s => s.EndAt, cancellationToken);

    public async Task<(VipSubscription Subscription, Payment Payment)> CreatePurchaseAsync(
        long venueId, VipPlan plan, string orderId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var subscription = new VipSubscription { VenueId = venueId, PlanId = plan.Id, Status = "pending", CreatedAt = now };
        db.VipSubscriptions.Add(subscription);
        await db.SaveChangesAsync(cancellationToken);
        // Tiền VIP thuộc nền tảng: commission = amount, owner_amount = 0, không chuyển cho chủ sân (ck_payments_vip_revenue).
        var payment = new Payment
        {
            Type = "vip", VipSubscriptionId = subscription.Id, Amount = plan.Price,
            Status = "pending", PayoutStatus = "none", TxnRef = orderId,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (subscription, payment);
    }

    public Task<VipPaymentRow?> GetPaymentAsync(long paymentId, CancellationToken cancellationToken) =>
        (from p in db.Payments.AsNoTracking()
         join s in db.VipSubscriptions on p.VipSubscriptionId equals (long?)s.Id
         join v in db.Venues on s.VenueId equals v.Id
         where p.Id == paymentId && p.Type == "vip"
         select new VipPaymentRow(p.Id, v.OwnerId, p.Status, s.Status, s.StartAt, s.EndAt))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<IVipCallbackScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken)
    {
        var target = await (from p in db.Payments.AsNoTracking()
                            join s in db.VipSubscriptions on p.VipSubscriptionId equals (long?)s.Id
                            where p.TxnRef == orderId && p.Type == "vip"
                            select new { PaymentId = p.Id, SubscriptionId = s.Id, s.VenueId, s.PlanId })
            .SingleOrDefaultAsync(cancellationToken);
        if (target is null) return null;

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Khóa cụm sân trước: hai gói của cùng cụm sân thanh toán cùng lúc vẫn được xếp nối tiếp đúng thứ tự.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT id FROM dbo.venues WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.VenueId}", cancellationToken);
            var payment = await db.Payments
                .FromSqlInterpolated($"SELECT * FROM dbo.payments WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.PaymentId}")
                .SingleAsync(cancellationToken);
            var subscription = await db.VipSubscriptions
                .FromSqlInterpolated($"SELECT * FROM dbo.vip_subscriptions WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.SubscriptionId}")
                .SingleAsync(cancellationToken);
            var durationDays = await db.VipPlans.Where(p => p.Id == target.PlanId).Select(p => p.DurationDays).SingleAsync(cancellationToken);
            var latestEnd = await db.VipSubscriptions
                .Where(s => s.VenueId == target.VenueId && s.Id != target.SubscriptionId && s.Status == "active")
                .MaxAsync(s => s.EndAt, cancellationToken);
            return new CallbackScope(db, transaction, payment, subscription, durationDays, latestEnd);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public Task<int> ExpireEndedAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.VipSubscriptions
            .Where(s => s.Status == "active" && s.EndAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "expired"), cancellationToken);

    public Task<int> CancelStalePendingAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken) =>
        db.VipSubscriptions
            .Where(s => s.Status == "pending" && s.CreatedAt < createdBefore)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "cancelled"), cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private sealed class CallbackScope(
        AppDbContext db, IDbContextTransaction transaction, Payment payment, VipSubscription subscription,
        int durationDays, DateTimeOffset? latestActiveEnd) : IVipCallbackScope
    {
        public Payment Payment { get; } = payment;
        public VipSubscription Subscription { get; } = subscription;
        public int DurationDays { get; } = durationDays;
        public DateTimeOffset? LatestActiveEnd { get; } = latestActiveEnd;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
