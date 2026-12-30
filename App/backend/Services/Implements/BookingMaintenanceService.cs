using DatSan.Api.Repositories.Interface;

namespace DatSan.Api.Services.Implements;

/// <summary>
/// Chạy nền mỗi phút (mục 6.1 tài liệu): hủy giữ chỗ quá hạn, đánh dấu lượt đã chơi xong là completed,
/// và dọn gói VIP (hết hạn → expired, lượt mua chờ thanh toán quá 24 giờ → cancelled).
/// Giao diện vốn đã tự coi giữ chỗ quá hạn là "hết hạn"; job này làm cho dữ liệu trong DB khớp theo.
/// Lỗi một lượt (mất kết nối DB...) chỉ ghi log, phút sau chạy lại.
/// </summary>
public sealed class BookingMaintenanceService(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<BookingMaintenanceService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IBookingMaintenanceRepository>();
                var (expired, completed) = await RunOnceAsync(repository, clock.GetUtcNow(), stoppingToken);
                if (expired + completed > 0)
                    logger.LogInformation("Dọn booking: {Expired} giữ chỗ hết hạn → cancelled, {Completed} lượt đã chơi → completed.",
                        expired, completed);
                var vip = scope.ServiceProvider.GetRequiredService<IVipRepository>();
                var (vipExpired, vipCancelled) = await VipService.RunMaintenanceAsync(vip, clock.GetUtcNow(), stoppingToken);
                if (vipExpired + vipCancelled > 0)
                    logger.LogInformation("Dọn VIP: {Expired} gói hết hạn → expired, {Cancelled} lượt mua chờ quá hạn → cancelled.",
                        vipExpired, vipCancelled);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogWarning(error, "Chưa dọn được booking ở lượt này; sẽ thử lại sau {Interval}.", Interval);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>Một lượt dọn; tách riêng để test không cần DB hay đồng hồ thật.</summary>
    public static async Task<(int Expired, int Completed)> RunOnceAsync(
        IBookingMaintenanceRepository repository, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = await repository.CancelExpiredHoldsAsync(now, BookingRules.ExpiredHoldReason, cancellationToken);
        var completed = await repository.CompletePlayedAsync(now, cancellationToken);
        return (expired, completed);
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try { return await timer.WaitForNextTickAsync(stoppingToken); }
        catch (OperationCanceledException) { return false; }
    }
}
