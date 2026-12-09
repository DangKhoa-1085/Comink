// Nghiệp vụ Album ảnh/video ([NC] mục 3.4).
using Comink.Application.Common;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Tạo, cập nhật, xóa và xem album ảnh/video theo quan hệ bạn bè.</summary>
public class AlbumService : IAlbumService
{
    private readonly ApplicationDbContext _db;

    public AlbumService(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<AlbumSummaryDto>>> GetUserAlbumsAsync(
        Guid viewerId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        var isOwner = viewerId == targetUserId;
        if (!isOwner &&
            await SocialLookup.IsBlockedEitherWayAsync(_db, viewerId, targetUserId, cancellationToken))
        {
            return OperationResult<IReadOnlyList<AlbumSummaryDto>>.Success([]);
        }

        var isFriend = !isOwner && await SocialLookup.AreFriendsAsync(_db, viewerId, targetUserId, cancellationToken);

        if (!isOwner && !isFriend)
        {
            var profileVisibility = await _db.UserSettings
                .AsNoTracking()
                .Where(s => s.UserId == targetUserId)
                .Select(s => s.ProfileVisibility)
                .FirstOrDefaultAsync(cancellationToken);

            if (string.Equals(profileVisibility, "Friends", StringComparison.Ordinal))
            {
                return OperationResult<IReadOnlyList<AlbumSummaryDto>>.Success([]);
            }
        }

        var query = _db.Albums
            .AsNoTracking()
            .Where(a => a.OwnerId == targetUserId);

        if (!isOwner)
        {
            query = isFriend
                ? query.Where(a => a.Visibility == Visibility.Public || a.Visibility == Visibility.Friends)
                : query.Where(a => a.Visibility == Visibility.Public);
        }

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id,
                a.OwnerId,
                a.Title,
                a.Description,
                a.Visibility,
                a.CoverMediaId,
                CoverUrl = a.CoverMedia != null && a.CoverMedia.DeletedAt == null
                    ? (a.CoverMedia.ThumbnailUrl ?? a.CoverMedia.Url)
                    : a.Items
                        .Where(i => i.Media.DeletedAt == null)
                        .OrderBy(i => i.SortOrder)
                        .ThenByDescending(i => i.AddedAt)
                        .Select(i => i.Media.ThumbnailUrl ?? i.Media.Url)
                        .FirstOrDefault(),
                ItemCount = a.Items.Count(i => i.Media.DeletedAt == null),
                a.CreatedAt,
                a.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        var dtos = rows
            .Select(r => new AlbumSummaryDto(
                r.Id,
                r.OwnerId,
                r.Title,
                r.Description,
                r.Visibility.ToString(),
                r.CoverMediaId,
                r.CoverUrl,
                r.ItemCount,
                isOwner,
                r.CreatedAt,
                r.UpdatedAt))
            .ToList();

        return OperationResult<IReadOnlyList<AlbumSummaryDto>>.Success(dtos);
    }

    /// <inheritdoc />
    public async Task<OperationResult<AlbumDetailDto>> GetByIdAsync(
        Guid viewerId,
        Guid albumId,
        CancellationToken cancellationToken = default)
    {
        var album = await _db.Albums
            .AsNoTracking()
            .Include(a => a.CoverMedia)
            .FirstOrDefaultAsync(a => a.Id == albumId, cancellationToken);

        if (album is null)
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.AlbumNotFound);
        }

        if (!await CanViewAsync(viewerId, album, cancellationToken))
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.AlbumNotFound);
        }

        var detail = await BuildDetailDtoAsync(album, viewerId == album.OwnerId, cancellationToken);
        return OperationResult<AlbumDetailDto>.Success(detail);
    }

    /// <inheritdoc />
    public async Task<OperationResult<AlbumSummaryDto>> CreateAsync(
        Guid currentUserId,
        CreateAlbumRequest request,
        CancellationToken cancellationToken = default)
    {
        var title = request.Title.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var visibility = Visibility.Friends;
        if (!string.IsNullOrWhiteSpace(request.Visibility))
        {
            if (!Enum.TryParse<Visibility>(request.Visibility, ignoreCase: false, out var parsed))
            {
                return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.ValidationFailed);
            }

            visibility = parsed;
        }

        var now = DateTimeOffset.UtcNow;
        var album = new Album
        {
            OwnerId = currentUserId,
            Title = title,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Visibility = visibility,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Albums.Add(album);
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<AlbumSummaryDto>.Success(new AlbumSummaryDto(
            album.Id,
            album.OwnerId,
            album.Title,
            album.Description,
            album.Visibility.ToString(),
            album.CoverMediaId,
            CoverUrl: null,
            ItemCount: 0,
            IsMine: true,
            album.CreatedAt,
            album.UpdatedAt));
    }

    /// <inheritdoc />
    public async Task<OperationResult<AlbumSummaryDto>> UpdateAsync(
        Guid currentUserId,
        Guid albumId,
        UpdateAlbumRequest request,
        CancellationToken cancellationToken = default)
    {
        var album = await _db.Albums
            .FirstOrDefaultAsync(a => a.Id == albumId && a.OwnerId == currentUserId, cancellationToken);

        if (album is null)
        {
            return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.AlbumNotFound);
        }

        if (request.Title is not null)
        {
            var trimmed = request.Title.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.ValidationFailed);
            }

            album.Title = trimmed;
        }

        if (request.Description is not null)
        {
            album.Description = string.IsNullOrWhiteSpace(request.Description)
                ? null
                : request.Description.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Visibility))
        {
            if (!Enum.TryParse<Visibility>(request.Visibility, ignoreCase: false, out var parsed))
            {
                return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.ValidationFailed);
            }

            album.Visibility = parsed;
        }

        if (request.CoverMediaId.HasValue)
        {
            var coverAsset = await _db.MediaAssets
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    m => m.Id == request.CoverMediaId.Value
                         && m.OwnerId == currentUserId
                         && m.DeletedAt == null,
                    cancellationToken);

            if (coverAsset is null)
            {
                return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.MediaNotOwned);
            }

            if (coverAsset.ResourceType == MediaResourceType.File)
            {
                return OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.AlbumItemInvalidType);
            }

            album.CoverMediaId = coverAsset.Id;
        }

        album.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var summary = await LoadSummaryAsync(album.Id, currentUserId, cancellationToken);
        return summary is null
            ? OperationResult<AlbumSummaryDto>.Failure(ErrorCodes.AlbumNotFound)
            : OperationResult<AlbumSummaryDto>.Success(summary);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> DeleteAsync(
        Guid currentUserId,
        Guid albumId,
        CancellationToken cancellationToken = default)
    {
        var album = await _db.Albums
            .FirstOrDefaultAsync(a => a.Id == albumId && a.OwnerId == currentUserId, cancellationToken);

        if (album is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.AlbumNotFound);
        }

        _db.Albums.Remove(album);
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<AlbumDetailDto>> AddItemsAsync(
        Guid currentUserId,
        Guid albumId,
        AddAlbumItemsRequest request,
        CancellationToken cancellationToken = default)
    {
        var album = await _db.Albums
            .FirstOrDefaultAsync(a => a.Id == albumId && a.OwnerId == currentUserId, cancellationToken);

        if (album is null)
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.AlbumNotFound);
        }

        var mediaIds = request.MediaIds.Distinct().ToList();
        if (mediaIds.Count == 0)
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var assets = await _db.MediaAssets
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id)
                        && m.OwnerId == currentUserId
                        && m.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (assets.Count != mediaIds.Count)
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.MediaNotOwned);
        }

        if (assets.Any(m => m.ResourceType == MediaResourceType.File))
        {
            return OperationResult<AlbumDetailDto>.Failure(ErrorCodes.AlbumItemInvalidType);
        }

        var existingItems = await _db.AlbumItems
            .AsNoTracking()
            .Where(i => i.AlbumId == albumId)
            .Select(i => new { i.MediaId, i.SortOrder })
            .ToListAsync(cancellationToken);

        var existingSet = existingItems.Select(i => i.MediaId).ToHashSet();
        var nextSortOrder = existingItems.Count == 0
            ? (short)0
            : (short)(existingItems.Max(i => i.SortOrder) + 1);

        var now = DateTimeOffset.UtcNow;
        var addedAny = false;
        foreach (var mediaId in mediaIds)
        {
            if (existingSet.Contains(mediaId))
            {
                continue;
            }

            _db.AlbumItems.Add(new AlbumItem
            {
                AlbumId = albumId,
                MediaId = mediaId,
                SortOrder = nextSortOrder++,
                AddedAt = now
            });
            addedAny = true;
        }

        if (album.CoverMediaId is null)
        {
            album.CoverMediaId = mediaIds[0];
        }

        if (addedAny)
        {
            album.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);

        var refreshed = await _db.Albums
            .AsNoTracking()
            .Include(a => a.CoverMedia)
            .FirstAsync(a => a.Id == albumId, cancellationToken);

        var detail = await BuildDetailDtoAsync(refreshed, isMine: true, cancellationToken);
        return OperationResult<AlbumDetailDto>.Success(detail);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> RemoveItemAsync(
        Guid currentUserId,
        Guid albumId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var album = await _db.Albums
            .FirstOrDefaultAsync(a => a.Id == albumId && a.OwnerId == currentUserId, cancellationToken);

        if (album is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.AlbumNotFound);
        }

        var item = await _db.AlbumItems
            .FirstOrDefaultAsync(i => i.AlbumId == albumId && i.MediaId == mediaId, cancellationToken);

        if (item is not null)
        {
            _db.AlbumItems.Remove(item);

            if (album.CoverMediaId == mediaId)
            {
                album.CoverMediaId = await _db.AlbumItems
                    .AsNoTracking()
                    .Where(i => i.AlbumId == albumId && i.MediaId != mediaId && i.Media.DeletedAt == null)
                    .OrderBy(i => i.SortOrder)
                    .ThenByDescending(i => i.AddedAt)
                    .Select(i => (Guid?)i.MediaId)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            album.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return OperationResult<bool>.Success(true);
    }

    private async Task<bool> CanViewAsync(Guid viewerId, Album album, CancellationToken cancellationToken)
    {
        if (viewerId == album.OwnerId)
        {
            return true;
        }

        if (await SocialLookup.IsBlockedEitherWayAsync(_db, viewerId, album.OwnerId, cancellationToken))
        {
            return false;
        }

        return album.Visibility switch
        {
            Visibility.Public => true,
            Visibility.Friends => await SocialLookup.AreFriendsAsync(_db, viewerId, album.OwnerId, cancellationToken),
            _ => false
        };
    }

    private async Task<AlbumSummaryDto?> LoadSummaryAsync(
        Guid albumId,
        Guid viewerId,
        CancellationToken cancellationToken)
    {
        var row = await _db.Albums
            .AsNoTracking()
            .Where(a => a.Id == albumId)
            .Select(a => new
            {
                a.Id,
                a.OwnerId,
                a.Title,
                a.Description,
                a.Visibility,
                a.CoverMediaId,
                CoverUrl = a.CoverMedia != null && a.CoverMedia.DeletedAt == null
                    ? (a.CoverMedia.ThumbnailUrl ?? a.CoverMedia.Url)
                    : a.Items
                        .Where(i => i.Media.DeletedAt == null)
                        .OrderBy(i => i.SortOrder)
                        .ThenByDescending(i => i.AddedAt)
                        .Select(i => i.Media.ThumbnailUrl ?? i.Media.Url)
                        .FirstOrDefault(),
                ItemCount = a.Items.Count(i => i.Media.DeletedAt == null),
                a.CreatedAt,
                a.UpdatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new AlbumSummaryDto(
                row.Id,
                row.OwnerId,
                row.Title,
                row.Description,
                row.Visibility.ToString(),
                row.CoverMediaId,
                row.CoverUrl,
                row.ItemCount,
                row.OwnerId == viewerId,
                row.CreatedAt,
                row.UpdatedAt);
    }

    private async Task<AlbumDetailDto> BuildDetailDtoAsync(
        Album album,
        bool isMine,
        CancellationToken cancellationToken)
    {
        var items = await _db.AlbumItems
            .AsNoTracking()
            .Where(i => i.AlbumId == album.Id && i.Media.DeletedAt == null)
            .OrderBy(i => i.SortOrder)
            .ThenByDescending(i => i.AddedAt)
            .Select(i => new AlbumItemDto(
                i.MediaId,
                i.Media.Url,
                i.Media.ThumbnailUrl,
                i.Media.ResourceType.ToString(),
                i.Media.MimeType,
                i.Media.OriginalFilename,
                i.Media.SizeBytes,
                i.Media.Width,
                i.Media.Height,
                i.Media.DurationSeconds,
                i.SortOrder,
                i.AddedAt))
            .ToListAsync(cancellationToken);

        var coverUrl = album.CoverMedia is not null && album.CoverMedia.DeletedAt is null
            ? (album.CoverMedia.ThumbnailUrl ?? album.CoverMedia.Url)
            : items.FirstOrDefault()?.ThumbnailUrl ?? items.FirstOrDefault()?.Url;

        return new AlbumDetailDto(
            album.Id,
            album.OwnerId,
            album.Title,
            album.Description,
            album.Visibility.ToString(),
            album.CoverMediaId,
            coverUrl,
            isMine,
            album.CreatedAt,
            album.UpdatedAt,
            items);
    }
}
