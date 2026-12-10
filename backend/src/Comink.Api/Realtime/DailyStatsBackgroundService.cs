// Background service định kỳ tổng hợp `daily_stats` phục vụ Dashboard quản trị.
using Comink.Application.Admin.Abstractions;

namespace Comink.Api.Realtime;

/// <summary>
/// Cập nhật bảng <c>daily_stats</c> định kỳ mỗi 6 giờ (và một lượt nhẹ sau khi khởi động 30 giây)
/// để dữ liệu thống kê theo ngày luôn sẵn sàng mà không cần quét các bảng lớn khi mở Dashboard.
/// </summary>
public class DailyStatsBackgroundService : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DailyStatsBackgroundService> _logger;

    public DailyStatsBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<DailyStatsBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        await RebuildSafeAsync(stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await RebuildSafeAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RebuildSafeAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var moderationService = scope.ServiceProvider.GetRequiredService<IAdminModerationService>();
            var result = await moderationService.RebuildDailyStatsAsync(days: 7, stoppingToken);
            if (result.Succeeded)
            {
                _logger.LogInformation("Đã tổng hợp daily_stats cho {Days} ngày gần nhất", result.Value);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Bình thường khi ứng dụng dừng.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể tổng hợp daily_stats định kỳ (sẽ thử lại ở chu kỳ sau)");
        }
    }
}
