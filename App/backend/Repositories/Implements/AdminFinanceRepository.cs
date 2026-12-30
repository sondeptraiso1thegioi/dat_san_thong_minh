using DatSan.Api.Data;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class AdminFinanceRepository(AppDbContext db) : IAdminFinanceRepository
{
    public async Task<IReadOnlyList<RefundRow>> ListRefundsAsync(string status, CancellationToken cancellationToken) =>
        await (from p in db.Payments.AsNoTracking()
               join b in db.Bookings on p.BookingId equals b.Id
               join c in db.Courts on b.CourtId equals c.Id
               join v in db.Venues on c.VenueId equals v.Id
               join owner in db.Users on v.OwnerId equals owner.Id
               join player in db.Users on b.UserId equals player.Id
               where p.Type == "booking" && p.Status == status
               select new RefundRow(
                   p.Id, b.Id, p.Amount, p.Status, player.Name, player.Phone, player.Email,
                   v.Name, owner.Name, c.Name, c.Sport, b.StartAt, b.EndAt, b.CancelReason,
                   p.PaidAt ?? p.CreatedAt, p.TxnRef, p.TransactionNo))
            .ToListAsync(cancellationToken);

    public Task<Payment?> GetBookingPaymentAsync(long paymentId, CancellationToken cancellationToken) =>
        db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId && p.Type == "booking", cancellationToken);

    public async Task<IReadOnlyList<PayoutRow>> ListPendingPayoutsAsync(long? ownerId, CancellationToken cancellationToken) =>
        await (from p in db.Payments.AsNoTracking()
               join b in db.Bookings on p.BookingId equals b.Id
               join c in db.Courts on b.CourtId equals c.Id
               join v in db.Venues on c.VenueId equals v.Id
               join owner in db.Users on v.OwnerId equals owner.Id
               join player in db.Users on b.UserId equals player.Id
               where p.Type == "booking" && p.Status == "paid" && p.PayoutStatus == "pending"
                   && (ownerId == null || v.OwnerId == ownerId)
               select new PayoutRow(
                   p.Id, b.Id, owner.Id, owner.Name, owner.Email, owner.Phone, v.Name, c.Name, c.Sport, player.Name,
                   b.StartAt, b.EndAt, p.Amount, p.CommissionAmount, p.OwnerAmount, p.PaidAt ?? p.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetPaymentsAsync(IReadOnlyCollection<long> paymentIds, CancellationToken cancellationToken)
    {
        var ids = paymentIds.ToList();
        return await db.Payments.Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
