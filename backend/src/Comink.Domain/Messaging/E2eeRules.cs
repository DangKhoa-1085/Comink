// Quy tắc và giới hạn cho Mã hóa đầu cuối (E2EE) trong module Nhắn tin.
namespace Comink.Domain.Messaging;

/// <summary>Hằng số và hàm kiểm tra thuần cho khóa định danh và khóa phòng E2EE.</summary>
public static class E2eeRules
{
    public const int MinKdfIterations = 100_000;
    public const int MaxKdfIterations = 1_000_000;
    public const int MaxPublicKeyLength = 2048;
    public const int MaxEncryptedPrivateKeyLength = 8192;
    public const int MaxWrappedKeyLength = 1024;
    public const int MaxSaltOrIvLength = 64;
    public const int MaxFingerprintLength = 64;

    /// <summary>Dung lượng tối đa của một tệp đã mã hóa đầu cuối trên client (50 MB an toàn cho RAM trình duyệt).</summary>
    public const long MaxEncryptedMediaBytes = 50L * 1024 * 1024;

    public static bool IsValidIterations(int iterations) =>
        iterations is >= MinKdfIterations and <= MaxKdfIterations;

    public static bool IsValidFingerprint(string? fingerprint) =>
        !string.IsNullOrWhiteSpace(fingerprint) &&
        fingerprint.Trim().Length is >= 8 and <= MaxFingerprintLength;
}
