using DatSan.Api.Data;
using DatSan.Api.Models;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DatSan.Api.Repositories.Implements;

public sealed class PaymentRepository(AppDbContext db) : IPaymentRepository
{
    public async Task<IPaymentScope?> LockForCheckoutAsync(long bookingId, long userId, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM dbo.bookings WITH (UPDLOCK, HOLDLOCK) WHERE id = {bookingId} AND user_id = {userId}")
                .SingleOrDefaultAsync(cancellationToken);
            if (booking is null)
            {
                await transaction.DisposeAsync();
                return null;
            }
            var payment = await db.Payments
                .Where(p => p.Type == "booking" && p.BookingId == bookingId && p.Status == "pending")
                .OrderByDescending(p => p.Id)
                .FirstOrDefaultAsync(cancellationToken);
            return new Scope(db, transaction, booking, payment);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public async Task<IPaymentScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken)
    {
        var target = await db.Payments.AsNoTracking()
            .Where(p => p.TxnRef == orderId && p.Type == "booking" && p.BookingId != null)
            .Join(db.Bookings, p => p.BookingId, b => b.Id, (p, b) => new { PaymentId = p.Id, BookingId = b.Id, b.CourtId })
            .SingleOrDefaultAsync(cancellationToken);
        if (target is null) return null;

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT id FROM dbo.courts WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.CourtId}", cancellationToken);
            var payment = await db.Payments
                .FromSqlInterpolated($"SELECT * FROM dbo.payments WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.PaymentId}")
                .SingleAsync(cancellationToken);
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM dbo.bookings WITH (UPDLOCK, HOLDLOCK) WHERE id = {target.BookingId}")
                .SingleAsync(cancellationToken);
            return new Scope(db, transaction, booking, payment);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private sealed class Scope(AppDbContext db, IDbContextTransaction transaction, Booking booking, Payment? payment) : IPaymentScope
    {
        public Booking Booking { get; } = booking;
        public Payment? Payment { get; private set; } = payment;

        public void AddPayment(Payment newPayment)
        {
            db.Payments.Add(newPayment);
            Payment = newPayment;
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
