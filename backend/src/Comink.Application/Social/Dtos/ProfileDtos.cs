// DTO của nhóm Hồ sơ — hợp đồng với web/app (docs/05_api_contract.md mục 3).
namespace Comink.Application.Social.Dtos;

/// <summary>Hồ sơ đầy đủ của chính người dùng đang đăng nhập.</summary>
public record MyProfileDto(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    string? Bio,
    string? AvatarUrl,
    string? CoverUrl,
    string? Location,
    DateOnly? DateOfBirth,
    int FollowerCount,
    int FollowingCount,
    int FriendCount,
    string Language,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt,
    bool EmailConfirmed = false,
    string ProfileVisibility = "Everyone",
    string DefaultPostVisibility = "Friends",
    string WhoCanMessage = "Friends",
    string WhoCanCall = "Friends",
    bool ShowOnlineStatus = true,
    bool ShowReadReceipts = true);

/// <summary>Yêu cầu sửa hồ sơ; trường nào bỏ trống thì giữ nguyên.</summary>
public record UpdateProfileRequest(
    string? DisplayName,
    string? Bio,
    string? Location,
    DateOnly? DateOfBirth,
    string? AvatarUrl = null,
    string? CoverUrl = null);

/// <summary>Yêu cầu sửa cài đặt giao diện và quyền riêng tư.</summary>
public record UpdateSettingsRequest(
    string? Language = null,
    string? ProfileVisibility = null,
    string? DefaultPostVisibility = null,
    string? WhoCanMessage = null,
    string? WhoCanCall = null,
    bool? ShowOnlineStatus = null,
    bool? ShowReadReceipts = null);
