// Nghiệp vụ hồ sơ cá nhân: xem và sửa thông tin, ngôn ngữ và cài đặt quyền riêng tư của chính mình.
using Comink.Application.Common;
using Comink.Application.Identity.Abstractions;
using Comink.Application.Social.Dtos;

namespace Comink.Application.Social;

/// <summary>Dịch vụ hồ sơ cá nhân.</summary>
public class ProfileService
{
    /// <summary>Ngôn ngữ giao diện được hỗ trợ (docs/01_COMINK_SPEC.md mục 3.9).</summary>
    public static readonly string[] SupportedLanguages = ["vi", "en"];

    /// <summary>Phạm vi hiển thị hồ sơ hợp lệ (docs/03_database_design.md mục 4).</summary>
    public static readonly string[] SupportedProfileVisibilities = ["Everyone", "Friends"];

    /// <summary>Phạm vi mặc định khi đăng bài viết.</summary>
    public static readonly string[] SupportedPostVisibilities = ["Public", "Friends", "OnlyMe"];

    /// <summary>Phạm vi người được phép nhắn tin / gọi thoại.</summary>
    public static readonly string[] SupportedAudienceScopes = ["Everyone", "Friends", "Nobody"];

    private readonly IIdentityService _identityService;

    public ProfileService(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    /// <summary>Lấy hồ sơ của người dùng đang đăng nhập.</summary>
    public async Task<OperationResult<MyProfileDto>> GetMyProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _identityService.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return OperationResult<MyProfileDto>.Failure(ErrorCodes.NotFound);
        }

        var roles = await _identityService.GetRolesAsync(userId, cancellationToken);
        return OperationResult<MyProfileDto>.Success(Map(user, roles));
    }

    /// <summary>Sửa hồ sơ của người dùng đang đăng nhập.</summary>
    public async Task<OperationResult<MyProfileDto>> UpdateMyProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var updated = await _identityService.UpdateProfileAsync(
            userId,
            request.DisplayName,
            request.Bio,
            request.Location,
            request.DateOfBirth,
            request.AvatarUrl,
            request.CoverUrl,
            cancellationToken);

        if (!updated.Succeeded)
        {
            return OperationResult<MyProfileDto>.Failure(
                updated.Error == IdentityFailure.NotFound ? ErrorCodes.NotFound : ErrorCodes.InternalError);
        }

        return await GetMyProfileAsync(userId, cancellationToken);
    }

    /// <summary>Sửa cài đặt ngôn ngữ và quyền riêng tư của người dùng đang đăng nhập.</summary>
    public async Task<OperationResult<MyProfileDto>> UpdateMySettingsAsync(
        Guid userId,
        UpdateSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Language is not null ||
            request.ProfileVisibility is not null ||
            request.DefaultPostVisibility is not null ||
            request.WhoCanMessage is not null ||
            request.WhoCanCall is not null ||
            request.ShowOnlineStatus.HasValue ||
            request.ShowReadReceipts.HasValue)
        {
            var updated = await _identityService.UpdatePrivacySettingsAsync(
                userId,
                new PrivacySettingsUpdate(
                    request.Language,
                    request.ProfileVisibility,
                    request.DefaultPostVisibility,
                    request.WhoCanMessage,
                    request.WhoCanCall,
                    request.ShowOnlineStatus,
                    request.ShowReadReceipts),
                cancellationToken);

            if (!updated.Succeeded)
            {
                return OperationResult<MyProfileDto>.Failure(
                    updated.Error == IdentityFailure.NotFound ? ErrorCodes.NotFound : ErrorCodes.InternalError);
            }
        }

        return await GetMyProfileAsync(userId, cancellationToken);
    }

    private static MyProfileDto Map(IdentityUserData user, IReadOnlyList<string> roles) =>
        new(
            user.Id,
            user.UserName,
            user.Email,
            user.DisplayName,
            string.IsNullOrWhiteSpace(user.Bio) ? null : user.Bio,
            user.AvatarUrl,
            user.CoverUrl,
            user.Location,
            user.DateOfBirth,
            user.FollowerCount,
            user.FollowingCount,
            user.FriendCount,
            user.Language,
            roles,
            user.CreatedAt,
            user.EmailConfirmed,
            user.ProfileVisibility,
            user.DefaultPostVisibility,
            user.WhoCanMessage,
            user.WhoCanCall,
            user.ShowOnlineStatus,
            user.ShowReadReceipts);
}
