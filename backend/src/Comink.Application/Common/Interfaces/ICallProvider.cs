// Interface nhà cung cấp gọi thoại/video (LiveKit, Agora, Twilio, v.v.)
namespace Comink.Application.Common.Interfaces;

/// <summary>Kết quả khởi tạo phiên ghi âm trên nhà cung cấp gọi.</summary>
public record CallRecordingStartResult(string EgressId, string StoragePath);

/// <summary>
/// Hợp đồng với nhà cung cấp gọi thoại/video.
/// Cài đặt cụ thể ở Infrastructure (LiveKit).
/// </summary>
public interface ICallProvider
{
    /// <summary>Đã cấu hình đủ LiveKit + S3/Supabase để ghi âm hay chưa.</summary>
    bool IsRecordingConfigured { get; }

    /// <summary>
    /// Tạo room mới cho cuộc gọi, trả về tên room ở phía nhà cung cấp.
    /// </summary>
    Task<string> CreateRoomAsync(string roomName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cấp access token ngắn hạn để user tham gia room.
    /// </summary>
    Task<string> GenerateAccessTokenAsync(
        string roomName,
        string userId,
        string displayName,
        bool canPublish = true,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Kết thúc/xóa room ở nhà cung cấp.
    /// </summary>
    Task EndRoomAsync(string roomName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bắt đầu ghi âm hai chiều (chỉ âm thanh) của phòng và đẩy thẳng lên S3/Supabase.
    /// </summary>
    Task<CallRecordingStartResult> StartAudioRecordingAsync(
        string roomName,
        string filePath,
        CancellationToken cancellationToken = default);

    /// <summary>Dừng phiên ghi âm đang chạy trên LiveKit Egress.</summary>
    Task StopRecordingAsync(string egressId, CancellationToken cancellationToken = default);
}
