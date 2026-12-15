// Entity ánh xạ bảng `user_e2ee_keys` — lưu khóa công khai và bản sao lưu khóa riêng tư đã mã hóa bằng PIN.
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>
/// Cặp khóa định danh ECDH P-256 của người dùng. Khóa riêng tư chỉ lưu ở dạng bản mã hóa AES-GCM
/// bảo vệ bởi mã PIN (server không bao giờ biết PIN hay khóa riêng tư).
/// </summary>
public class UserE2eeKey
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string PublicKeyJwk { get; set; } = string.Empty;
    public string EncryptedPrivateKey { get; set; } = string.Empty;
    public string KeySalt { get; set; } = string.Empty;
    public string KeyIv { get; set; } = string.Empty;
    public int KdfIterations { get; set; }
    public string KeyFingerprint { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
