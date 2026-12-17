// Entity ánh xạ bảng `call_recordings` — lưu thông tin phiên ghi âm cuộc gọi qua LiveKit Egress.
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>
/// Một tệp ghi âm của cuộc gọi (âm thanh 2 chiều do LiveKit Egress đẩy lên S3/Supabase).
/// </summary>
public class CallRecording
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CallId { get; set; }
    public Call Call { get; set; } = null!;

    public Guid StartedBy { get; set; }
    public ApplicationUser Starter { get; set; } = null!;

    /// <summary>Mã phiên Egress do LiveKit cấp khi bắt đầu ghi âm (duy nhất).</summary>
    public string EgressId { get; set; } = string.Empty;

    public CallRecordingStatus Status { get; set; } = CallRecordingStatus.Recording;

    /// <summary>Đường dẫn tương đối trên bucket (ví dụ: `recordings/{callId}/{recordingId}.mp4`).</summary>
    public string StoragePath { get; set; } = string.Empty;

    /// <summary>URL công khai để phát/tải tệp sau khi LiveKit Egress hoàn tất.</summary>
    public string? FileUrl { get; set; }

    public string Format { get; set; } = "mp4";

    public int? DurationSeconds { get; set; }

    public long? SizeBytes { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? EndedAt { get; set; }
}
