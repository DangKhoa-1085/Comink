// Unit test cho CallRingTimeoutTracker (không phụ thuộc Docker).
using Comink.Infrastructure.Calls;

namespace Comink.Api.IntegrationTests;

public class CallRingTimeoutTrackerTests
{
    [Fact]
    public void GetEarliestExpiry_TraVeNullKhiChuaCoCuocGoi()
    {
        var tracker = new CallRingTimeoutTracker();
        Assert.Null(tracker.GetEarliestExpiry());
    }

    [Fact]
    public void TrackRingingCall_TraVeMocHetHanSomNhat()
    {
        var tracker = new CallRingTimeoutTracker();
        var now = DateTimeOffset.UtcNow;
        var laterCall = Guid.CreateVersion7();
        var earlierCall = Guid.CreateVersion7();

        tracker.TrackRingingCall(laterCall, now.AddSeconds(30));
        tracker.TrackRingingCall(earlierCall, now.AddSeconds(10));

        Assert.Equal(now.AddSeconds(10), tracker.GetEarliestExpiry());
    }

    [Fact]
    public void UntrackCall_GoBoCuocGoiKhoiHangDoi()
    {
        var tracker = new CallRingTimeoutTracker();
        var now = DateTimeOffset.UtcNow;
        var call1 = Guid.CreateVersion7();
        var call2 = Guid.CreateVersion7();

        tracker.TrackRingingCall(call1, now.AddSeconds(10));
        tracker.TrackRingingCall(call2, now.AddSeconds(25));

        tracker.UntrackCall(call1);
        Assert.Equal(now.AddSeconds(25), tracker.GetEarliestExpiry());

        tracker.UntrackCall(call2);
        Assert.Null(tracker.GetEarliestExpiry());
    }

    [Fact]
    public void PruneExpired_ChiXoaCuocGoiDaQuaHan()
    {
        var tracker = new CallRingTimeoutTracker();
        var now = DateTimeOffset.UtcNow;
        var expired1 = Guid.CreateVersion7();
        var expired2 = Guid.CreateVersion7();
        var active = Guid.CreateVersion7();

        tracker.TrackRingingCall(expired1, now.AddSeconds(-5));
        tracker.TrackRingingCall(expired2, now);
        tracker.TrackRingingCall(active, now.AddSeconds(20));

        var removed = tracker.PruneExpired(now);

        Assert.Equal(2, removed);
        Assert.Equal(now.AddSeconds(20), tracker.GetEarliestExpiry());
    }

    [Fact]
    public async Task WaitForSignalAsync_DuocDanhThucKhiCoCuocGoiMoi()
    {
        var tracker = new CallRingTimeoutTracker();
        var waitTask = tracker.WaitForSignalAsync(timeout: TimeSpan.FromSeconds(5));

        tracker.TrackRingingCall(Guid.CreateVersion7(), DateTimeOffset.UtcNow.AddSeconds(30));

        var completed = await Task.WhenAny(waitTask, Task.Delay(TimeSpan.FromSeconds(2)));
        Assert.Same(waitTask, completed);
    }
}
