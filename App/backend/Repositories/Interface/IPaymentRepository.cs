using DatSan.Api.Models;

namespace DatSan.Api.Repositories.Interface;

/// <summary>
/// Booking và payment đã khóa trong một transaction. Dispose mà chưa Commit thì rollback.
/// </summary>
public interface IPaymentScope : IAsyncDisposable
{
    Booking Booking { get; }
    Payment? Payment { get; }
    void AddPayment(Payment payment);
    /// <summary>Lưu thay đổi và commit transaction.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IPaymentRepository
{
    /// <summary>
    /// Khóa booking của người chơi (UPDLOCK) kèm payment 'pending' mới nhất của nó, để hai lần bấm
    /// Thanh toán cùng lúc không tạo hai hóa đơn. Null nếu booking không có hoặc của người khác.
    /// </summary>
    Task<IPaymentScope?> LockForCheckoutAsync(long bookingId, long userId, CancellationToken cancellationToken);

    /// <summary>
    /// Khóa theo thứ tự sân con → payment → booking (cùng thứ tự khóa sân con khi giữ chỗ),
    /// để callback trùng lặp và việc dọn giữ chỗ hết hạn không chạy chéo nhau. Null nếu không có orderId.
    /// </summary>
    Task<IPaymentScope?> LockForCallbackAsync(string orderId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
