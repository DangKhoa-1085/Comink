// Cổng chống spam và giới hạn tần suất theo nghiệp vụ (dùng Redis ở tầng Infrastructure).
namespace Comink.Application.Common.Interfaces;

/// <summary>
/// Kiểm tra chống gửi lặp nội dung spam và cooldown thao tác nhạy cảm.
/// </summary>
public interface ISpamProtectionService
{
    /// <summary>
    /// Kiểm tra xem người dùng có đang gửi lặp nội dung giống hệt nhau quá nhanh trong cùng phạm vi không.
    /// Trả <c>true</c> nếu phát hiện spam và cần chặn.
    /// </summary>
    Task<bool> IsDuplicateSpamAsync(
        Guid userId,
        string scope,
        string? content,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cố gắng giữ khóa cooldown trong khoảng <paramref name="cooldown"/>.
    /// Trả <c>true</c> nếu được phép thực hiện, <c>false</c> nếu đang trong thời gian chờ.
    /// </summary>
    Task<bool> TryAcquireCooldownAsync(
        string key,
        TimeSpan cooldown,
        CancellationToken cancellationToken = default);
}
