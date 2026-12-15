// Triển khai theo dõi thời điểm hết hạn cuộc gọi trong RAM bằng ConcurrentDictionary + SemaphoreSlim.
using System.Collections.Concurrent;
using Comink.Application.Calls.Abstractions;

namespace Comink.Infrastructure.Calls;

/// <summary>
/// Giữ trạng thái cuộc gọi đang đổ chuông ở mức tiến trình đơn để không phải poll PostgreSQL mỗi vài giây.
/// </summary>
public sealed class CallRingTimeoutTracker : ICallRingTimeoutTracker
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _ringingCalls = new();
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <inheritdoc />
    public void TrackRingingCall(Guid callId, DateTimeOffset expiresAt)
    {
        _ringingCalls[callId] = expiresAt;
        WakeUp();
    }

    /// <inheritdoc />
    public void UntrackCall(Guid callId)
    {
        if (_ringingCalls.TryRemove(callId, out _))
        {
            WakeUp();
        }
    }

    /// <inheritdoc />
    public DateTimeOffset? GetEarliestExpiry()
    {
        DateTimeOffset? earliest = null;
        foreach (var entry in _ringingCalls)
        {
            if (earliest is null || entry.Value < earliest.Value)
            {
                earliest = entry.Value;
            }
        }

        return earliest;
    }

    /// <inheritdoc />
    public int PruneExpired(DateTimeOffset now)
    {
        var removed = 0;
        foreach (var entry in _ringingCalls)
        {
            if (entry.Value <= now && _ringingCalls.TryRemove(entry.Key, out _))
            {
                removed++;
            }
        }

        return removed;
    }

    /// <inheritdoc />
    public async Task WaitForSignalAsync(TimeSpan? timeout, CancellationToken cancellationToken = default)
    {
        if (timeout is null)
        {
            await _signal.WaitAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var clamped = timeout.Value < TimeSpan.Zero ? TimeSpan.Zero : timeout.Value;
        await _signal.WaitAsync(clamped, cancellationToken).ConfigureAwait(false);
    }

    private void WakeUp()
    {
        if (_signal.CurrentCount == 0)
        {
            try
            {
                _signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Đã có tín hiệu chờ sẵn ở luồng khác.
            }
        }
    }
}
