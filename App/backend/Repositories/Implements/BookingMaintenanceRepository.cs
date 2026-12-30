using DatSan.Api.Data;
using DatSan.Api.Repositories.Interface;
using Microsoft.EntityFrameworkCore;

namespace DatSan.Api.Repositories.Implements;

public sealed class BookingMaintenanceRepository(AppDbContext db) : IBookingMaintenanceRepository
{
    // Chỉ chạm booking đã hết hạn: callback thanh toán chỉ xác nhận booking còn hạn (khóa sân con → payment → booking),
    // nên hai bên không tranh cùng một dòng. Callback đến muộn vẫn được PaymentService xử lý như "hết hạn".
    public Task<int> CancelExpiredHoldsAsync(DateTimeOffset now, string reason, CancellationToken cancellationToken) =>
        db.Bookings
            .Where(b => b.Status == "pending" && (b.HoldExpiresAt == null || b.HoldExpiresAt <= now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.Status, "cancelled")
                .SetProperty(b => b.CancelReason, reason), cancellationToken);

    public Task<int> CompletePlayedAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Bookings
            .Where(b => b.Status == "confirmed" && b.EndAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "completed"), cancellationToken);
}
