// Tìm người dùng (gõ không dấu) và hồ sơ công khai.
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Tìm kiếm người dùng theo tên hiển thị/tên đăng nhập, không phân biệt dấu tiếng Việt.</summary>
public class UserDirectoryService : IUserDirectoryService
{
    private const string ActiveAccountStatus = "Active";

    private readonly ApplicationDbContext _db;

    public UserDirectoryService(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<UserSummaryDto>>> SearchAsync(
        Guid currentUserId,
        string search,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        // Chấp nhận cả `@username` lẫn `username`; gõ chỉ `@` hoặc rỗng thì báo lỗi validate.
        var term = UserSearchHelper.NormalizeKeyword(search);
        if (term.Length == 0)
        {
            return OperationResult<PagedList<UserSummaryDto>>.Failure(ErrorCodes.ValidationFailed);
        }

        var pageSize = SocialPaging.Normalize(limit);

        // Chuẩn bị sẵn pattern trong C# (escape `_`, `%`, `\`) để EF dịch thành SQL LIKE thuần.
        var escapedUserTerm = UserSearchHelper.EscapeLike(term);
        var userPrefixPattern = $"{escapedUserTerm}%";
        var userContainsPattern = $"%{escapedUserTerm}%";

        var unaccentedDisplayTerm = UserSearchHelper.RemoveVietnameseDiacritics(term);
        var escapedDisplayTerm = UserSearchHelper.EscapeLike(unaccentedDisplayTerm);
        var displayPrefixPattern = $"{escapedDisplayTerm}%";
        var displayContainsPattern = $"%{escapedDisplayTerm}%";

        var decoded = UserSearchHelper.TryDecodeCursor(cursor);
        var blockedIds = SocialLookup.BlockedUserIdsEitherWay(_db, currentUserId);

        var baseQuery = from u in _db.Users.AsNoTracking()
                        join p in _db.UserProfiles.AsNoTracking() on u.Id equals p.UserId
                        where u.AccountStatus == ActiveAccountStatus
                              && u.Id != currentUserId
                              // Tài khoản Admin là tài khoản ẩn: không xuất hiện trong danh bạ với bất kỳ ai
                              // (kể cả admin khác) — quản lý ở /api/admin/users.
                              && !AdminAccounts.Ids(_db).Contains(u.Id)
                              && !blockedIds.Contains(u.Id)
                              && (EF.Functions.Like(u.UserName!.ToLower(), userContainsPattern, "\\") ||
                                  EF.Functions.Like(
                                      CominkDbFunctions.ImmutableUnaccent(p.DisplayName.ToLower()),
                                      displayContainsPattern,
                                      "\\"))
                        select new
                        {
                            u.Id,
                            u.UserName,
                            u.CreatedAt,
                            p.DisplayName,
                            p.AvatarUrl,
                            p.Bio,
                            // Ưu tiên khớp `@username` (0: khớp đúng → 1: bắt đầu → 2: chứa)
                            // rồi mới tới tên hiển thị không dấu (3: bắt đầu → 4: chứa).
                            MatchRank =
                                u.UserName!.ToLower() == term ? 0 :
                                EF.Functions.Like(u.UserName!.ToLower(), userPrefixPattern, "\\") ? 1 :
                                EF.Functions.Like(u.UserName!.ToLower(), userContainsPattern, "\\") ? 2 :
                                EF.Functions.Like(
                                    CominkDbFunctions.ImmutableUnaccent(p.DisplayName.ToLower()),
                                    displayPrefixPattern,
                                    "\\") ? 3 : 4
                        };

        // Phân trang con trỏ giữ nguyên thứ tự ưu tiên: (MatchRank tăng dần, CreatedAt giảm dần, Id giảm dần).
        if (decoded is not null)
        {
            var cursorRank = decoded.Value.MatchRank;
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            baseQuery = baseQuery.Where(x =>
                x.MatchRank > cursorRank ||
                (x.MatchRank == cursorRank &&
                 (x.CreatedAt < cursorCreatedAt ||
                  (x.CreatedAt == cursorCreatedAt && x.Id.CompareTo(cursorId) < 0))));
        }

        var rows = await baseQuery
            .OrderBy(x => x.MatchRank)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var pageRows = hasMore ? rows.Take(pageSize).ToList() : rows;
        var relationships = await SocialLookup.GetRelationshipsAsync(
            _db,
            currentUserId,
            pageRows.Select(r => r.Id).ToList(),
            cancellationToken);

        var items = pageRows
            .Select(r => new UserSummaryDto(
                r.Id,
                r.UserName ?? string.Empty,
                r.DisplayName,
                r.AvatarUrl,
                r.Bio,
                relationships[r.Id]))
            .ToList();

        var nextCursor = hasMore && pageRows.Count > 0
            ? UserSearchHelper.EncodeCursor(pageRows[^1].MatchRank, pageRows[^1].CreatedAt, pageRows[^1].Id)
            : null;

        return OperationResult<PagedList<UserSummaryDto>>.Success(
            new PagedList<UserSummaryDto>(items, nextCursor, hasMore));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PublicProfileDto>> GetPublicProfileAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.Profile)
            .Include(u => u.Settings)
            .FirstOrDefaultAsync(
                u => u.Id == targetUserId && u.AccountStatus == ActiveAccountStatus,
                cancellationToken);

        if (user is null)
        {
            return OperationResult<PublicProfileDto>.Failure(ErrorCodes.NotFound);
        }

        // Tài khoản Admin ẩn với người dùng thường: trả 404 như không tồn tại (không dùng 403
        // để không tiết lộ tài khoản). Admin khác và chính họ vẫn xem được.
        if (!await AdminAccounts.IsVisibleToAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<PublicProfileDto>.Failure(ErrorCodes.NotFound);
        }

        if (currentUserId != targetUserId)
        {
            var (isBlockedByMe, isBlockingMe) = await SocialLookup.GetBlockPairAsync(
                _db,
                currentUserId,
                targetUserId,
                cancellationToken);

            // Người bị chặn thấy 404 (ẩn hoàn toàn); người chặn chỉ thấy trạng thái để Bỏ chặn.
            if (isBlockingMe)
            {
                return OperationResult<PublicProfileDto>.Failure(ErrorCodes.NotFound);
            }

            if (isBlockedByMe)
            {
                return OperationResult<PublicProfileDto>.Success(new PublicProfileDto(
                    user.Id,
                    user.UserName ?? string.Empty,
                    user.Profile?.DisplayName ?? string.Empty,
                    Bio: null,
                    AvatarUrl: user.Profile?.AvatarUrl,
                    CoverUrl: null,
                    Location: null,
                    FollowerCount: 0,
                    FollowingCount: 0,
                    FriendCount: 0,
                    user.CreatedAt,
                    new RelationshipDto(
                        FriendshipRelation.None,
                        Following: false,
                        FollowedBy: false,
                        IsBlockedByMe: true,
                        IsBlockingMe: false)));
            }
        }

        var relationships = await SocialLookup.GetRelationshipsAsync(
            _db,
            currentUserId,
            [targetUserId],
            cancellationToken);

        var relationship = relationships[targetUserId];
        var profile = user.Profile;
        var restrictByPrivacy = currentUserId != targetUserId
            && string.Equals(user.Settings?.ProfileVisibility, "Friends", StringComparison.Ordinal)
            && !string.Equals(relationship.Friendship, FriendshipRelation.Friends, StringComparison.Ordinal);

        if (restrictByPrivacy)
        {
            return OperationResult<PublicProfileDto>.Success(new PublicProfileDto(
                user.Id,
                user.UserName ?? string.Empty,
                profile?.DisplayName ?? string.Empty,
                Bio: null,
                profile?.AvatarUrl,
                CoverUrl: null,
                Location: null,
                profile?.FollowerCount ?? 0,
                profile?.FollowingCount ?? 0,
                profile?.FriendCount ?? 0,
                user.CreatedAt,
                relationship,
                IsPrivateRestricted: true));
        }

        return OperationResult<PublicProfileDto>.Success(new PublicProfileDto(
            user.Id,
            user.UserName ?? string.Empty,
            profile?.DisplayName ?? string.Empty,
            string.IsNullOrWhiteSpace(profile?.Bio) ? null : profile!.Bio,
            profile?.AvatarUrl,
            profile?.CoverUrl,
            profile?.Location,
            profile?.FollowerCount ?? 0,
            profile?.FollowingCount ?? 0,
            profile?.FriendCount ?? 0,
            user.CreatedAt,
            relationship));
    }
}
