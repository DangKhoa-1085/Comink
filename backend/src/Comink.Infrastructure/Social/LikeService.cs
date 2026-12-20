// Nghiệp vụ thích, thả cảm xúc và xem danh sách người tương tác bài viết (docs/05_api_contract.md mục 7.5).
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Domain.Social;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Thả/đổi/gỡ cảm xúc bài viết và trả danh sách người đã tương tác, giữ cột đếm đồng bộ.</summary>
public class LikeService : ILikeService
{
    private const string ActiveAccountStatus = "Active";
    private readonly ApplicationDbContext _db;

    public LikeService(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public Task<OperationResult<bool>> LikeAsync(
        Guid currentUserId,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        ReactAsync(currentUserId, postId, null, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<bool>> ReactAsync(
        Guid currentUserId,
        Guid postId,
        string? reactionType,
        CancellationToken cancellationToken = default)
    {
        if (!PostReactionRules.TryParseOrDefault(reactionType, out var parsedType))
        {
            return OperationResult<bool>.Failure(ErrorCodes.ValidationFailed);
        }

        var post = await PostAccess.FindVisiblePostAsync(_db, currentUserId, postId, tracked: true, cancellationToken);
        if (post is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.PostNotFound);
        }

        var existing = await _db.PostLikes
            .FirstOrDefaultAsync(l => l.PostId == postId && l.UserId == currentUserId, cancellationToken);

        // Đã thả cảm xúc trước đó: cùng loại thì giữ nguyên, khác loại thì cập nhật (không tăng like_count).
        if (existing is not null)
        {
            if (existing.ReactionType == parsedType)
            {
                return OperationResult<bool>.Success(true);
            }

            existing.ReactionType = parsedType;
            existing.CreatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            return OperationResult<bool>.Success(true);
        }

        _db.PostLikes.Add(new PostLike
        {
            PostId = postId,
            UserId = currentUserId,
            ReactionType = parsedType
        });
        post.LikeCount = FriendshipRules.Increment(post.LikeCount);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Hai request cùng lúc: khóa chính kép chặn bản ghi trùng.
            return OperationResult<bool>.Success(true);
        }

        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> UnlikeAsync(
        Guid currentUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await PostAccess.FindVisiblePostAsync(_db, currentUserId, postId, tracked: true, cancellationToken);
        if (post is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.PostNotFound);
        }

        var like = await _db.PostLikes
            .FirstOrDefaultAsync(l => l.PostId == postId && l.UserId == currentUserId, cancellationToken);

        if (like is null)
        {
            return OperationResult<bool>.Success(true);
        }

        _db.PostLikes.Remove(like);
        post.LikeCount = FriendshipRules.Decrement(post.LikeCount);
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PostReactionsResponse>> GetReactionsAsync(
        Guid currentUserId,
        Guid postId,
        string? reactionType,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var post = await PostAccess.FindVisiblePostAsync(_db, currentUserId, postId, tracked: false, cancellationToken);
        if (post is null)
        {
            return OperationResult<PostReactionsResponse>.Failure(ErrorCodes.PostNotFound);
        }

        PostReactionType? filter = null;
        if (!string.IsNullOrWhiteSpace(reactionType))
        {
            if (!PostReactionRules.TryParseStrict(reactionType, out var parsedFilter))
            {
                return OperationResult<PostReactionsResponse>.Failure(ErrorCodes.ValidationFailed);
            }

            filter = parsedFilter;
        }

        var pageSize = SocialPaging.Normalize(limit);
        var decoded = CursorCodec.TryDecode(cursor);
        var blockedIds = SocialLookup.BlockedUserIdsEitherWay(_db, currentUserId);

        var baseQuery = _db.PostLikes
            .AsNoTracking()
            .Where(l => l.PostId == postId)
            .Where(l => !blockedIds.Contains(l.UserId))
            .Where(l => l.User.AccountStatus == ActiveAccountStatus);

        var grouped = await baseQuery
            .GroupBy(l => l.ReactionType)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var counts = grouped
            .OrderByDescending(g => g.Count)
            .ThenBy(g => (int)g.Type)
            .Select(g => new PostReactionCountDto(g.Type.ToString(), g.Count))
            .ToList();

        var totalCount = counts.Sum(c => c.Count);

        var pageQuery = baseQuery;
        if (filter is not null)
        {
            pageQuery = pageQuery.Where(l => l.ReactionType == filter.Value);
        }

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorUserId = decoded.Value.Id;
            pageQuery = pageQuery.Where(l =>
                l.CreatedAt < cursorCreatedAt ||
                (l.CreatedAt == cursorCreatedAt && l.UserId.CompareTo(cursorUserId) < 0));
        }

        var rows = await pageQuery
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.UserId)
            .Take(pageSize + 1)
            .Select(l => new { l.UserId, l.ReactionType, l.CreatedAt })
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var pageRows = hasMore ? rows.Take(pageSize).ToList() : rows;

        var summaries = await SocialLookup.GetUserSummariesAsync(
            _db,
            currentUserId,
            pageRows.Select(r => r.UserId).ToList(),
            cancellationToken);
        var summaryById = summaries.ToDictionary(s => s.Id);

        var items = new List<PostReactionItemDto>(pageRows.Count);
        foreach (var row in pageRows)
        {
            if (!summaryById.TryGetValue(row.UserId, out var user))
            {
                continue;
            }

            items.Add(new PostReactionItemDto(user, row.ReactionType.ToString(), row.CreatedAt));
        }

        var nextCursor = hasMore && pageRows.Count > 0
            ? CursorCodec.Encode(pageRows[^1].CreatedAt, pageRows[^1].UserId)
            : null;

        return OperationResult<PostReactionsResponse>.Success(
            new PostReactionsResponse(totalCount, counts, items, nextCursor, hasMore));
    }
}
