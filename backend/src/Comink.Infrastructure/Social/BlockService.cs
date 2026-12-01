// Nghiệp vụ chặn và bỏ chặn người dùng (NC Bảo mật — docs/03_database_design.md mục 3.2).
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Domain.Social;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Chặn, bỏ chặn và liệt kê tài khoản đã chặn.</summary>
public class BlockService : IBlockService
{
    private readonly ApplicationDbContext _db;

    public BlockService(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> BlockAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (FriendshipRules.IsSelfPair(currentUserId, targetUserId))
        {
            return OperationResult<bool>.Failure(ErrorCodes.SocialCannotBlockSelf);
        }

        // Không cho chặn tài khoản Admin hoặc tài khoản không tồn tại/đã khóa — trả 404.
        if (!await AdminAccounts.IsActiveAndInteractableAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<bool>.Failure(ErrorCodes.NotFound);
        }

        var alreadyBlocked = await _db.Blocks
            .AsNoTracking()
            .AnyAsync(b => b.BlockerId == currentUserId && b.BlockedId == targetUserId, cancellationToken);

        if (alreadyBlocked)
        {
            return OperationResult<bool>.Success(true);
        }

        // Trong cùng một transaction: ghi nhận chặn, đồng thời xóa kết bạn và theo dõi 2 chiều.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        _db.Blocks.Add(new Block
        {
            BlockerId = currentUserId,
            BlockedId = targetUserId,
            CreatedAt = DateTimeOffset.UtcNow
        });

        var friendships = await _db.Friendships
            .Where(f =>
                (f.RequesterId == currentUserId && f.AddresseeId == targetUserId) ||
                (f.RequesterId == targetUserId && f.AddresseeId == currentUserId))
            .ToListAsync(cancellationToken);

        var hadAcceptedFriend = friendships.Any(f => f.Status == FriendshipStatus.Accepted);
        if (friendships.Count > 0)
        {
            _db.Friendships.RemoveRange(friendships);
        }

        var follows = await _db.Follows
            .Where(f =>
                (f.FollowerId == currentUserId && f.FolloweeId == targetUserId) ||
                (f.FollowerId == targetUserId && f.FolloweeId == currentUserId))
            .ToListAsync(cancellationToken);

        var iFollowedTarget = follows.Any(f => f.FollowerId == currentUserId && f.FolloweeId == targetUserId);
        var targetFollowedMe = follows.Any(f => f.FollowerId == targetUserId && f.FolloweeId == currentUserId);
        if (follows.Count > 0)
        {
            _db.Follows.RemoveRange(follows);
        }

        if (hadAcceptedFriend || iFollowedTarget || targetFollowedMe)
        {
            var profiles = await _db.UserProfiles
                .Where(p => p.UserId == currentUserId || p.UserId == targetUserId)
                .ToListAsync(cancellationToken);

            foreach (var profile in profiles)
            {
                if (hadAcceptedFriend)
                {
                    profile.FriendCount = FriendshipRules.Decrement(profile.FriendCount);
                }

                if (profile.UserId == currentUserId)
                {
                    if (iFollowedTarget)
                    {
                        profile.FollowingCount = FriendshipRules.Decrement(profile.FollowingCount);
                    }
                    if (targetFollowedMe)
                    {
                        profile.FollowerCount = FriendshipRules.Decrement(profile.FollowerCount);
                    }
                }
                else if (profile.UserId == targetUserId)
                {
                    if (iFollowedTarget)
                    {
                        profile.FollowerCount = FriendshipRules.Decrement(profile.FollowerCount);
                    }
                    if (targetFollowedMe)
                    {
                        profile.FollowingCount = FriendshipRules.Decrement(profile.FollowingCount);
                    }
                }
            }
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            _db.ChangeTracker.Clear();

            var exists = await _db.Blocks
                .AsNoTracking()
                .AnyAsync(b => b.BlockerId == currentUserId && b.BlockedId == targetUserId, cancellationToken);
            return exists
                ? OperationResult<bool>.Success(true)
                : OperationResult<bool>.Failure(ErrorCodes.InternalError);
        }

        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> UnblockAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (FriendshipRules.IsSelfPair(currentUserId, targetUserId))
        {
            return OperationResult<bool>.Failure(ErrorCodes.SocialCannotBlockSelf);
        }

        var block = await _db.Blocks.FirstOrDefaultAsync(
            b => b.BlockerId == currentUserId && b.BlockedId == targetUserId,
            cancellationToken);

        if (block is null)
        {
            return OperationResult<bool>.Success(true);
        }

        _db.Blocks.Remove(block);
        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<BlockedUserDto>>> GetBlockedAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = SocialPaging.Normalize(limit);
        var decoded = CursorCodec.TryDecode(cursor);

        var query = _db.Blocks
            .AsNoTracking()
            .Where(b => b.BlockerId == currentUserId);

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(b =>
                b.CreatedAt < cursorCreatedAt ||
                (b.CreatedAt == cursorCreatedAt && b.BlockedId.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.BlockedId)
            .Take(pageSize + 1)
            .Select(b => new
            {
                Id = b.BlockedId,
                UserName = b.Blocked.UserName ?? string.Empty,
                DisplayName = b.Blocked.Profile != null
                    ? b.Blocked.Profile.DisplayName
                    : (b.Blocked.UserName ?? string.Empty),
                AvatarUrl = b.Blocked.Profile != null ? b.Blocked.Profile.AvatarUrl : null,
                BlockedAt = b.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var pageRows = hasMore ? rows.Take(pageSize).ToList() : rows;
        var items = pageRows
            .Select(r => new BlockedUserDto(r.Id, r.UserName, r.DisplayName, r.AvatarUrl, r.BlockedAt))
            .ToList();

        var nextCursor = hasMore && pageRows.Count > 0
            ? CursorCodec.Encode(pageRows[^1].BlockedAt, pageRows[^1].Id)
            : null;

        return OperationResult<PagedList<BlockedUserDto>>.Success(
            new PagedList<BlockedUserDto>(items, nextCursor, hasMore));
    }
}
