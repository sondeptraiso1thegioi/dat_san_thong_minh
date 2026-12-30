namespace DatSan.Api.Repositories.Interface;

/// <summary>Các câu cập nhật hàng loạt cho job dọn booking (BookingMaintenanceService).</summary>
public interface IBookingMaintenanceRepository
{
    /// <summary>pending đã quá hold_expires_at → cancelled. Trả số dòng đổi.</summary>
    Task<int> CancelExpiredHoldsAsync(DateTimeOffset now, string reason, CancellationToken cancellationToken);

    /// <summary>confirmed đã qua end_at → completed. Trả số dòng đổi.</summary>
    Task<int> CompletePlayedAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
