// Trạng thái một phiên ghi âm cuộc gọi (LiveKit Egress).
namespace Comink.Domain.Enums;

/// <summary>Vòng đời của bản ghi âm cuộc gọi thoại/video.</summary>
public enum CallRecordingStatus
{
    Recording = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3
}
