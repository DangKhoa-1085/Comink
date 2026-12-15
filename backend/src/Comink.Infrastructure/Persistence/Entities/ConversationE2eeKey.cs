// Entity ánh xạ bảng `conversation_e2ee_keys` — phong bì khóa phòng mã hóa riêng cho từng thành viên.
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>
/// Phong bì chứa khóa đối xứng AES-256 của một hội thoại ở một phiên bản (<see cref="KeyVersion"/>)
/// được bọc bằng ECDH P-256 + HKDF-SHA256 riêng cho từng thành viên (<see cref="UserId"/>).
/// </summary>
public class ConversationE2eeKey
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public int KeyVersion { get; set; }

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string WrappedKey { get; set; } = string.Empty;
    public string WrapIv { get; set; } = string.Empty;
    public string SenderPublicKeyJwk { get; set; } = string.Empty;

    public Guid CreatedBy { get; set; }
    public ApplicationUser Creator { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
