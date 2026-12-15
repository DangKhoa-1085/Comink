// Background service đóng các cuộc gọi quá giờ đổ chuông (docs/05_api_contract.md mục 9.1:
// "Đổ chuông tối đa 30 giây, quá hạn → NoAnswer") theo cơ chế hướng sự kiện để tiết kiệm DB compute.
using Comink.Application.Calls.Abstractions;

namespace Comink.Api.Realtime;

/// <summary>
/// Tự động dọn cuộc gọi hết hạn đổ chuông dựa trên tín hiệu từ <see cref="ICallRingTimeoutTracker"/>:
/// chỉ quét CSDL 1 lần lúc khởi động (đề phòng server vừa restart) và khi thực sự có cuộc gọi quá hạn 30s;
/// khi không có cuộc gọi nào đang đổ chuông, service ngủ hoàn toàn trong RAM (0 truy vấn DB).
/// </summary>
public class CallRingTimeoutService : BackgroundService
{
    private static readonly TimeSpan ExpiryBuffer = TimeSpan.FromMilliseconds(250);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICallRingTimeoutTracker _tracker;
    private readonly ILogger<CallRingTimeoutService> _logger;

    public CallRingTimeoutService(
        IServiceScopeFactory scopeFactory,
        ICallRingTimeoutTracker tracker,
        ILogger<CallRingTimeoutService> logger)
    {
        _scopeFactory = scopeFactory;
        _tracker = tracker;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Quét 1 lần duy nhất lúc khởi động để dọn cuộc gọi còn sót nếu server vừa restart.
        await RunTimeoutSweepSafeAsync(stoppingToken).ConfigureAwait(false);

        while (!stoppingToken.IsCancellationRequested)
        {
            var earliest = _tracker.GetEarliestExpiry();
            if (earliest is null)
            {
                await _tracker.WaitForSignalAsync(timeout: null, stoppingToken).ConfigureAwait(false);
                continue;
            }

            // Cộng thêm 250ms để chắc chắn điều kiện `CreatedAt < now - RingTimeoutSeconds` đã thỏa khi chạy SQL.
            var delay = earliest.Value - DateTimeOffset.UtcNow + ExpiryBuffer;
            if (delay > TimeSpan.Zero)
            {
                await _tracker.WaitForSignalAsync(delay, stoppingToken).ConfigureAwait(false);
                continue;
            }

            var expiredCount = _tracker.PruneExpired(DateTimeOffset.UtcNow);
            if (expiredCount > 0)
            {
                await RunTimeoutSweepSafeAsync(stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task RunTimeoutSweepSafeAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var callService = scope.ServiceProvider.GetRequiredService<ICallService>();
            await callService.TimeoutRingingCallsAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Bình thường khi ứng dụng dừng.
        }
        catch (Exception exception)
        {
            // Không để lỗi một lần quét làm chết vòng lặp.
            _logger.LogError(exception, "Lỗi khi dọn cuộc gọi hết giờ đổ chuông");
        }
    }
}
