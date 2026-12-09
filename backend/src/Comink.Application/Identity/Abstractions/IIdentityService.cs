// Cổng (port) cho nghiệp vụ tài khoản. Tầng Application sở hữu luồng nghiệp vụ;
// chi tiết ASP.NET Core Identity nằm ở Infrastructure (quy tắc phụ thuộc: Application không tham chiếu Infrastructure).
namespace Comink.Application.Identity.Abstractions;

/// <summary>
/// Dữ liệu người dùng ở dạng trung lập với công nghệ, dùng trong tầng Application.
/// </summary>
public record IdentityUserData(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string Bio,
    string? AvatarUrl,
    string? CoverUrl,
    string? Location,
    DateOnly? DateOfBirth,
    int FollowerCount,
    int FollowingCount,
    int FriendCount,
    string Language,
    string AccountStatus,
    string? LockedReason,
    DateTimeOffset? LockedAt,
    DateTimeOffset CreatedAt,
    bool EmailConfirmed = false,
    string ProfileVisibility = "Everyone",
    string DefaultPostVisibility = "Friends",
    string WhoCanMessage = "Friends",
    string WhoCanCall = "Friends",
    bool ShowOnlineStatus = true,
    bool ShowReadReceipts = true);

/// <summary>Dữ liệu cập nhật cài đặt giao diện và quyền riêng tư.</summary>
public record PrivacySettingsUpdate(
    string? Language = null,
    string? ProfileVisibility = null,
    string? DefaultPostVisibility = null,
    string? WhoCanMessage = null,
    string? WhoCanCall = null,
    bool? ShowOnlineStatus = null,
    bool? ShowReadReceipts = null);

/// <summary>Kết quả thực hiện một thao tác ở kho tài khoản.</summary>
public enum IdentityFailure
{
    None = 0,

    /// <summary>Email đã được dùng.</summary>
    DuplicateEmail,

    /// <summary>Tên đăng nhập đã được dùng.</summary>
    DuplicateUserName,

    /// <summary>Mật khẩu không đạt chính sách của Identity.</summary>
    PasswordPolicyViolation,

    /// <summary>Dữ liệu người dùng không hợp lệ (email sai định dạng...).</summary>
    InvalidUserData,

    /// <summary>Token không hợp lệ hoặc đã hết hạn.</summary>
    InvalidToken,

    /// <summary>Mật khẩu hiện tại không đúng.</summary>
    InvalidCurrentPassword,

    /// <summary>Email đã được xác minh trước đó.</summary>
    EmailAlreadyConfirmed,

    /// <summary>Không tìm thấy người dùng.</summary>
    NotFound,

    /// <summary>Lỗi khác chưa phân loại.</summary>
    Other
}

/// <summary>Kết quả của một thao tác ghi.</summary>
public record IdentityOperationResult(bool Succeeded, IdentityFailure Error, string? ErrorDetail = null)
{
    public static IdentityOperationResult Ok() => new(true, IdentityFailure.None);

    public static IdentityOperationResult Fail(IdentityFailure error, string? detail = null) =>
        new(false, error, detail);
}

/// <summary>
/// Hợp đồng truy cập kho tài khoản (ASP.NET Core Identity).
/// Cài đặt ở Infrastructure. Không trả entity Identity ra ngoài.
/// </summary>
public interface IIdentityService
{
    /// <summary>Tạo tài khoản mới cùng hồ sơ và cài đặt mặc định.</summary>
    Task<IdentityOperationResult> CreateUserAsync(
        string userName,
        string email,
        string password,
        string displayName,
        CancellationToken cancellationToken = default);

    /// <summary>Lấy dữ liệu người dùng theo id (kèm hồ sơ và cài đặt).</summary>
    Task<IdentityUserData?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Tìm người dùng theo email (không phân biệt hoa thường).</summary>
    Task<IdentityUserData?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kiểm tra mật khẩu và trả về id người dùng.
    /// Không tiết lộ tài khoản có tồn tại hay không: mọi trường hợp sai đều trả về null.
    /// </summary>
    Task<Guid?> ValidateCredentialsAsync(
        string emailOrUserName,
        string password,
        CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách role của người dùng.</summary>
    Task<IReadOnlyList<string>> GetRolesAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Sinh token xác minh email (đã mã hóa Base64Url an toàn qua URL).</summary>
    Task<string?> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Xác minh email bằng token.</summary>
    Task<IdentityOperationResult> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default);

    /// <summary>Sinh token đặt lại mật khẩu (đã mã hóa Base64Url an toàn qua URL).</summary>
    Task<string?> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Đặt lại mật khẩu mới bằng token đặt lại mật khẩu.</summary>
    Task<IdentityOperationResult> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);

    /// <summary>Đổi mật khẩu cho người dùng đang đăng nhập.</summary>
    Task<IdentityOperationResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);

    /// <summary>Cập nhật hồ sơ; trường nào null thì giữ nguyên.</summary>
    Task<IdentityOperationResult> UpdateProfileAsync(
        Guid userId,
        string? displayName,
        string? bio,
        string? location,
        DateOnly? dateOfBirth,
        string? avatarUrl = null,
        string? coverUrl = null,
        CancellationToken cancellationToken = default);

    /// <summary>Cập nhật ngôn ngữ giao diện (<c>vi</c> hoặc <c>en</c>).</summary>
    Task<IdentityOperationResult> UpdateLanguageAsync(
        Guid userId,
        string language,
        CancellationToken cancellationToken = default);

    /// <summary>Cập nhật cài đặt ngôn ngữ và quyền riêng tư; trường nào null thì giữ nguyên.</summary>
    Task<IdentityOperationResult> UpdatePrivacySettingsAsync(
        Guid userId,
        PrivacySettingsUpdate update,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Danh sách tài khoản cho trang quản trị, sắp xếp theo (created_at, id) giảm dần.
    /// Trả về tối đa <paramref name="limit"/> bản ghi, bắt đầu sau <paramref name="cursor"/>.
    /// </summary>
    Task<IReadOnlyList<AdminUserData>> ListUsersAsync(
        string? search,
        DateTimeOffset? cursorCreatedAt,
        Guid? cursorId,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Đọc **nhanh** trạng thái tài khoản theo khóa chính (không nạp hồ sơ/cài đặt).
    /// Dùng ở mỗi request đã xác thực để chặn ngay access token của tài khoản bị khóa
    /// (Giai đoạn 5, quyết định D1). Trả null nếu không tìm thấy người dùng.
    /// </summary>
    Task<string?> GetAccountStatusAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Đổi trạng thái tài khoản (khóa/mở khóa) và ghi nhận người thực hiện.
    /// Khóa: đặt <c>account_status = Locked</c> kèm lý do/thời điểm/admin.
    /// Mở khóa: đưa về <c>Active</c> và xóa các cột `locked_*`.
    /// </summary>
    Task<IdentityOperationResult> SetAccountStatusAsync(
        Guid userId,
        string accountStatus,
        string? reason,
        Guid? changedBy,
        CancellationToken cancellationToken = default);
}

/// <summary>Một dòng trong danh sách tài khoản của trang quản trị.</summary>
public record AdminUserData(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string AccountStatus,
    string? LockedReason,
    DateTimeOffset? LockedAt,
    DateTimeOffset CreatedAt);
