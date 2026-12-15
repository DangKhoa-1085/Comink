// Theo dõi trong RAM các cuộc gọi đang đổ chuông để chỉ đánh thức job dọn hết hạn khi cần.
namespace Comink.Application.Calls.Abstractions;

/// <summary>
/// Hàng đợi theo dõi thời điểm hết hạn đổ chuông của các cuộc gọi <c>Ringing</c> trong RAM,
/// giúp <c>CallRingTimeoutService</c> ngủ hoàn toàn (0 truy vấn DB) khi không có cuộc gọi nào đang đổ chuông.
/// </summary>
public interface ICallRingTimeoutTracker
{
    /// <summary>Ghi nhận một cuộc gọi đang đổ chuông và đánh thức vòng chờ tính lại mốc timeout.</summary>
    void TrackRingingCall(Guid callId, DateTimeOffset expiresAt);

    /// <summary>Gỡ cuộc gọi khỏi danh sách theo dõi khi đã có người nghe, từ chối hoặc kết thúc.</summary>
    void UntrackCall(Guid callId);

    /// <summary>Trả về mốc hết hạn sớm nhất trong các cuộc gọi đang đổ chuông, hoặc <c>null</c> nếu rỗng.</summary>
    DateTimeOffset? GetEarliestExpiry();

    /// <summary>Xóa các cuộc gọi có mốc hết hạn nhỏ hơn hoặc bằng <paramref name="now"/> và trả về số lượng đã gỡ.</summary>
    int PruneExpired(DateTimeOffset now);

    /// <summary>
    /// Chờ cho tới khi có tín hiệu thay đổi hoặc hết <paramref name="timeout"/> (nếu khác <c>null</c>).
    /// </summary>
    Task WaitForSignalAsync(TimeSpan? timeout, CancellationToken cancellationToken = default);
}
