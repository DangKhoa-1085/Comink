// Nghiệp vụ bài viết và bảng tin (docs/05_api_contract.md mục 7.4).
using Comink.Application.Admin.Abstractions;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Domain.Social;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Tạo / xem / sửa / xóa bài viết và bảng tin.</summary>
public class PostService : IPostService
{
    private readonly ApplicationDbContext _db;
    private readonly ISpamProtectionService? _spamProtection;
    private readonly IContentModerationService? _moderation;

    public PostService(
        ApplicationDbContext db,
        ISpamProtectionService? spamProtection = null,
        IContentModerationService? moderation = null)
    {
        _db = db;
        _spamProtection = spamProtection;
        _moderation = moderation;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PostDto>> CreateAsync(
        Guid currentUserId,
        CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim();
        var mediaIds = request.MediaIds?.Distinct().ToList() ?? [];
        var sharedPostId = request.SharedPostId;

        if (mediaIds.Count > PostLimits.MaxMediaPerPost)
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.PostTooManyMedia);
        }

        Visibility visibility;
        if (string.IsNullOrWhiteSpace(request.Visibility))
        {
            // Bỏ trống thì lấy phạm vi mặc định trong cài đặt người dùng (M0).
            var defaultVisibility = await _db.UserSettings
                .AsNoTracking()
                .Where(s => s.UserId == currentUserId)
                .Select(s => s.DefaultPostVisibility)
                .FirstOrDefaultAsync(cancellationToken);

            visibility = ParseVisibility(defaultVisibility) ?? Visibility.Friends;
        }
        else
        {
            var parsed = ParseVisibility(request.Visibility);
            if (parsed is null)
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.ValidationFailed);
            }

            visibility = parsed.Value;
        }

        // Bài rỗng chỉ hợp lệ khi có ảnh hoặc là bài chia sẻ.
        if (content is null && mediaIds.Count == 0 && sharedPostId is null)
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.PostContentRequired);
        }

        if (content is not null && _spamProtection is not null &&
            await _spamProtection.IsDuplicateSpamAsync(currentUserId, "post", content, cancellationToken))
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.SpamDetected);
        }

        ContentModerationEvaluation? moderationResult = null;
        if (content is not null && _moderation is not null)
        {
            moderationResult = await _moderation.EvaluateAsync(content, cancellationToken);
            if (moderationResult.IsBlocked)
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.ContentBlockedByModeration);
            }
        }

        if (mediaIds.Count > 0)
        {
            var ownedAssets = await _db.MediaAssets
                .AsNoTracking()
                .Where(m => mediaIds.Contains(m.Id)
                            && m.OwnerId == currentUserId
                            && m.Context == MediaContext.Post
                            && m.DeletedAt == null)
                .Select(m => new { m.Id, m.ResourceType })
                .ToListAsync(cancellationToken);

            if (ownedAssets.Count != mediaIds.Count)
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.PostMediaNotOwned);
            }

            // Bài viết trên bảng tin chỉ nhận Ảnh và Video, không cho phép đăng tệp tài liệu.
            if (ownedAssets.Any(m => m.ResourceType == MediaResourceType.File))
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.MediaUnsupportedType);
            }
        }

        Post? sharedPost = null;
        if (sharedPostId is not null)
        {
            sharedPost = await PostAccess.FindVisiblePostAsync(
                _db, currentUserId, sharedPostId.Value, tracked: true, cancellationToken);

            if (sharedPost is null)
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.PostNotFound);
            }
        }

        var post = new Post
        {
            AuthorId = currentUserId,
            Content = content,
            Visibility = visibility,
            SharedPostId = sharedPostId
        };

        short sortOrder = 0;
        foreach (var mediaId in mediaIds)
        {
            post.Media.Add(new PostMedia { MediaId = mediaId, SortOrder = sortOrder++ });
        }

        _db.Posts.Add(post);

        if (sharedPost is not null)
        {
            sharedPost.ShareCount = FriendshipRules.Increment(sharedPost.ShareCount);
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (moderationResult is { IsFlagged: true } && _moderation is not null)
        {
            await _moderation.CreateAutoFlagReportAsync(
                ReportTargetType.Post,
                post.Id,
                currentUserId,
                moderationResult.MatchedKeywords,
                cancellationToken);
        }

        return await GetByIdAsync(currentUserId, post.Id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PostDto>> GetByIdAsync(
        Guid currentUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await PostAccess.FindVisiblePostAsync(_db, currentUserId, postId, tracked: false, cancellationToken);
        if (post is null)
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.PostNotFound);
        }

        var dtos = await PostMapping.ToDtosAsync(_db, currentUserId, [post], cancellationToken);
        return OperationResult<PostDto>.Success(dtos[0]);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PostDto>> UpdateAsync(
        Guid currentUserId,
        Guid postId,
        UpdatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.DeletedAt == null, cancellationToken);
        if (post is null)
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.PostNotFound);
        }

        if (post.AuthorId != currentUserId)
        {
            return OperationResult<PostDto>.Failure(ErrorCodes.Forbidden);
        }

        if (request.Visibility is not null)
        {
            var parsed = ParseVisibility(request.Visibility);
            if (parsed is null)
            {
                return OperationResult<PostDto>.Failure(ErrorCodes.ValidationFailed);
            }

            post.Visibility = parsed.Value;
        }

        ContentModerationEvaluation? moderationResult = null;
        if (request.Content is not null)
        {
            var content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim();
            if (content is null)
            {
                var hasMedia = await _db.PostMediaLinks.AnyAsync(pm => pm.PostId == post.Id, cancellationToken);
                if (!hasMedia && post.SharedPostId is null)
                {
                    return OperationResult<PostDto>.Failure(ErrorCodes.PostContentRequired);
                }
            }
            else if (_moderation is not null)
            {
                moderationResult = await _moderation.EvaluateAsync(content, cancellationToken);
                if (moderationResult.IsBlocked)
                {
                    return OperationResult<PostDto>.Failure(ErrorCodes.ContentBlockedByModeration);
                }
            }

            post.Content = content;
        }

        post.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        if (moderationResult is { IsFlagged: true } && _moderation is not null)
        {
            await _moderation.CreateAutoFlagReportAsync(
                ReportTargetType.Post,
                post.Id,
                currentUserId,
                moderationResult.MatchedKeywords,
                cancellationToken);
        }

        return await GetByIdAsync(currentUserId, post.Id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> DeleteAsync(
        Guid currentUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.DeletedAt == null, cancellationToken);
        if (post is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.PostNotFound);
        }

        if (post.AuthorId != currentUserId)
        {
            return OperationResult<bool>.Failure(ErrorCodes.Forbidden);
        }

        post.DeletedAt = DateTimeOffset.UtcNow;

        if (post.SharedPostId is not null)
        {
            var original = await _db.Posts
                .FirstOrDefaultAsync(p => p.Id == post.SharedPostId.Value, cancellationToken);

            if (original is not null)
            {
                original.ShareCount = FriendshipRules.Decrement(original.ShareCount);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<PostDto>>> GetFeedAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = SocialPaging.Normalize(limit);
        var decoded = CursorCodec.TryDecode(cursor);

        // Đối tượng của bảng tin: bạn bè + người đang theo dõi + chính mình
        // (docs/03_database_design.md mục 5.3).
        var friendIds = _db.Friendships
            .Where(f => f.Status == FriendshipStatus.Accepted && f.RequesterId == currentUserId)
            .Select(f => f.AddresseeId)
            .Union(_db.Friendships
                .Where(f => f.Status == FriendshipStatus.Accepted && f.AddresseeId == currentUserId)
                .Select(f => f.RequesterId));

        var followingIds = _db.Follows
            .Where(f => f.FollowerId == currentUserId)
            .Select(f => f.FolloweeId);

        var blockedIds = SocialLookup.BlockedUserIdsEitherWay(_db, currentUserId);

        var query = _db.Posts
            .AsNoTracking()
            .Where(p => p.DeletedAt == null && p.Status == ContentStatus.Active)
            .Where(p => !blockedIds.Contains(p.AuthorId))
            .Where(p => p.AuthorId == currentUserId
                        || friendIds.Contains(p.AuthorId)
                        || followingIds.Contains(p.AuthorId))
            .Where(p => p.AuthorId == currentUserId
                        || p.Visibility == Visibility.Public
                        || (p.Visibility == Visibility.Friends && friendIds.Contains(p.AuthorId)));

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(p =>
                p.CreatedAt < cursorCreatedAt ||
                (p.CreatedAt == cursorCreatedAt && p.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        return await BuildPageAsync(currentUserId, rows, pageSize, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<PostDto>>> GetUserPostsAsync(
        Guid currentUserId,
        Guid targetUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!await SocialLookup.IsActiveUserAsync(_db, targetUserId, cancellationToken))
        {
            return OperationResult<PagedList<PostDto>>.Failure(ErrorCodes.NotFound);
        }

        // Trang cá nhân của tài khoản Admin cũng ẩn với người dùng thường (đồng bộ với hồ sơ).
        if (!await AdminAccounts.IsVisibleToAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<PagedList<PostDto>>.Failure(ErrorCodes.NotFound);
        }

        var isSelf = currentUserId == targetUserId;
        if (!isSelf &&
            await SocialLookup.IsBlockedEitherWayAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<PagedList<PostDto>>.Success(new PagedList<PostDto>([], null, false));
        }

        var pageSize = SocialPaging.Normalize(limit);
        var decoded = CursorCodec.TryDecode(cursor);
        var areFriends = await SocialLookup.AreFriendsAsync(_db, currentUserId, targetUserId, cancellationToken);

        if (!isSelf && !areFriends)
        {
            var profileVisibility = await _db.UserSettings
                .AsNoTracking()
                .Where(s => s.UserId == targetUserId)
                .Select(s => s.ProfileVisibility)
                .FirstOrDefaultAsync(cancellationToken);

            if (string.Equals(profileVisibility, "Friends", StringComparison.Ordinal))
            {
                return OperationResult<PagedList<PostDto>>.Success(new PagedList<PostDto>([], null, false));
            }
        }

        var query = _db.Posts
            .AsNoTracking()
            .Where(p => p.AuthorId == targetUserId && p.DeletedAt == null && p.Status == ContentStatus.Active)
            .Where(p => isSelf
                        || p.Visibility == Visibility.Public
                        || (p.Visibility == Visibility.Friends && areFriends));

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(p =>
                p.CreatedAt < cursorCreatedAt ||
                (p.CreatedAt == cursorCreatedAt && p.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        return await BuildPageAsync(currentUserId, rows, pageSize, cancellationToken);
    }

    private async Task<OperationResult<PagedList<PostDto>>> BuildPageAsync(
        Guid currentUserId,
        List<Post> rows,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var hasMore = rows.Count > pageSize;
        var pagePosts = hasMore ? rows.Take(pageSize).ToList() : rows;

        var items = await PostMapping.ToDtosAsync(_db, currentUserId, pagePosts, cancellationToken);

        var nextCursor = hasMore && pagePosts.Count > 0
            ? CursorCodec.Encode(pagePosts[^1].CreatedAt, pagePosts[^1].Id)
            : null;

        return OperationResult<PagedList<PostDto>>.Success(
            new PagedList<PostDto>(items, nextCursor, hasMore));
    }

    private static Visibility? ParseVisibility(string? value) => value switch
    {
        "Public" => Visibility.Public,
        "Friends" => Visibility.Friends,
        "OnlyMe" => Visibility.OnlyMe,
        _ => null
    };
}
