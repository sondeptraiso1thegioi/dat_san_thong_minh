using DatSan.Api.Config;
using DatSan.Api.Services.Interface;
using Microsoft.Extensions.Options;

namespace DatSan.Api.Services.Implements;

/// <summary>Chạy nền: cứ WeatherAlert:IntervalMinutes phút quét một lần các đơn sân ngoài trời sắp tới và gửi email cảnh báo.</summary>
public sealed class WeatherAlertJob(
    IServiceScopeFactory scopes, IOptionsMonitor<WeatherAlertOptions> options, TimeProvider clock, ILogger<WeatherAlertJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Đợi 1 phút sau khi khởi động để backend sẵn sàng rồi mới quét lượt đầu.
        if (!await DelayAsync(TimeSpan.FromMinutes(1), stoppingToken)) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (options.CurrentValue.Enabled)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var service = scope.ServiceProvider.GetRequiredService<IWeatherAlertService>();
                    var result = await service.ScanAsync(stoppingToken);
                    if (result.Alerted > 0)
                        logger.LogInformation("Cảnh báo thời tiết: đã báo {Alerted}/{Checked} đơn sân ngoài trời.", result.Alerted, result.Checked);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error)
                {
                    logger.LogWarning(error, "Lượt quét cảnh báo thời tiết bị lỗi; sẽ thử lại ở lượt sau.");
                }
            }
            var interval = TimeSpan.FromMinutes(Math.Clamp(options.CurrentValue.IntervalMinutes, 5, 24 * 60));
            if (!await DelayAsync(interval, stoppingToken)) return;
        }
    }

    private async Task<bool> DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try { await Task.Delay(delay, clock, stoppingToken); return true; }
        catch (OperationCanceledException) { return false; }
    }
}
