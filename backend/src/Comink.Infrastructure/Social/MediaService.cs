// Nghiệp vụ media: cấp thông tin upload, nhận tệp (dev), đăng ký tài sản và quản lý kho tệp.
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Social.Abstractions;
using Comink.Application.Social.Dtos;
using Comink.Domain.Enums;
using Comink.Domain.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Social;

/// <summary>Cấp thông tin upload, nhận tệp khi dev, đăng ký và quản lý tài sản media trong DB.</summary>
public class MediaService : IMediaService
{
    private readonly ApplicationDbContext _db;
    private readonly IMediaStorage _storage;

    public MediaService(ApplicationDbContext db, IMediaStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    /// <inheritdoc />
    public async Task<OperationResult<MediaSignatureDto>> GetSignatureAsync(
        Guid currentUserId,
        MediaSignatureRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!MediaLimits.AllowedContexts.Contains(request.Context))
        {
            return OperationResult<MediaSignatureDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var signature = await _storage.GenerateUploadSignatureAsync(request.Context, null, cancellationToken);

        return OperationResult<MediaSignatureDto>.Success(new MediaSignatureDto(
            signature.Provider,
            signature.UploadUrl,
            signature.Signature,
            signature.ApiKey,
            signature.CloudName,
            signature.Timestamp,
            signature.UploadPreset,
            signature.Folder));
    }

    /// <inheritdoc />
    public async Task<OperationResult<LocalUploadResultDto>> SaveLocalAsync(
        Guid currentUserId,
        string context,
        string fileName,
        string contentType,
        long sizeBytes,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        if (!MediaLimits.AllowedContexts.Contains(context))
        {
            return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var isEncryptedBlob = string.Equals(context, "Message", StringComparison.Ordinal) &&
                              MediaLimits.IsEncryptedBlob(contentType, fileName);

        string normalizedMime;
        string resourceTypeName;
        if (isEncryptedBlob)
        {
            normalizedMime = MediaLimits.EncryptedBlobMimeType;
            resourceTypeName = "File";
            if (sizeBytes <= 0 || sizeBytes > E2eeRules.MaxEncryptedMediaBytes)
            {
                return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.MediaTooLarge);
            }
        }
        else
        {
            normalizedMime = MediaLimits.NormalizeMimeType(contentType, fileName);
            var resolved = MediaLimits.ResolveResourceType(normalizedMime, fileName);
            if (resolved is null || !MediaLimits.IsAllowedForContext(context, resolved))
            {
                return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.MediaUnsupportedType);
            }

            resourceTypeName = resolved;
            if (sizeBytes <= 0 || sizeBytes > MediaLimits.MaxBytesForResourceType(resourceTypeName))
            {
                return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.MediaTooLarge);
            }
        }

        var usedBytes = await GetUsedBytesAsync(currentUserId, cancellationToken);
        if (usedBytes + sizeBytes > MediaLimits.MaxUserStorageBytes)
        {
            return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.MediaQuotaExceeded);
        }

        StoredMedia stored;
        try
        {
            stored = await _storage.SaveAsync(context, fileName, normalizedMime, sizeBytes, content, cancellationToken);
        }
        catch (NotSupportedException)
        {
            // Đang dùng Cloudinary: client phải tải trực tiếp, backend không nhận tệp.
            return OperationResult<LocalUploadResultDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var sanitizedFilename = SanitizeFilename(fileName);
        return OperationResult<LocalUploadResultDto>.Success(new LocalUploadResultDto(
            stored.Provider,
            stored.ProviderPublicId,
            stored.Url,
            stored.MimeType,
            stored.SizeBytes,
            stored.ThumbnailUrl,
            sanitizedFilename,
            resourceTypeName));
    }

    /// <inheritdoc />
    public async Task<OperationResult<MediaAssetDto>> RegisterAsync(
        Guid currentUserId,
        RegisterMediaRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!MediaLimits.AllowedContexts.Contains(request.Context))
        {
            return OperationResult<MediaAssetDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var isEncryptedMedia = request.IsEncrypted &&
                               string.Equals(request.Context, "Message", StringComparison.Ordinal);

        string normalizedMime;
        string resourceTypeName;
        if (isEncryptedMedia)
        {
            normalizedMime = MediaLimits.EncryptedBlobMimeType;
            resourceTypeName = request.ResourceType is "Image" or "Video" or "File"
                ? request.ResourceType
                : "File";
            if (request.SizeBytes <= 0 || request.SizeBytes > E2eeRules.MaxEncryptedMediaBytes)
            {
                return OperationResult<MediaAssetDto>.Failure(ErrorCodes.MediaTooLarge);
            }
        }
        else
        {
            normalizedMime = MediaLimits.NormalizeMimeType(request.MimeType, request.OriginalFilename);
            var resolved = MediaLimits.ResolveResourceType(normalizedMime, request.OriginalFilename);
            if (resolved is null || !MediaLimits.IsAllowedForContext(request.Context, resolved))
            {
                return OperationResult<MediaAssetDto>.Failure(ErrorCodes.MediaUnsupportedType);
            }

            resourceTypeName = resolved;
            if (request.SizeBytes <= 0 || request.SizeBytes > MediaLimits.MaxBytesForResourceType(resourceTypeName))
            {
                return OperationResult<MediaAssetDto>.Failure(ErrorCodes.MediaTooLarge);
            }
        }

        if (string.IsNullOrWhiteSpace(request.ProviderPublicId) || string.IsNullOrWhiteSpace(request.Url))
        {
            return OperationResult<MediaAssetDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var provider = ParseProvider(_storage.Provider);

        // Kiểm tra idempotency trước khi kiểm tra quota để tránh cộng trùng dung lượng của chính tệp này.
        var existing = await _db.MediaAssets
            .AsNoTracking()
            .FirstOrDefaultAsync(
                m => m.ProviderPublicId == request.ProviderPublicId && m.OwnerId == currentUserId,
                cancellationToken);

        if (existing is not null)
        {
            return OperationResult<MediaAssetDto>.Success(ToAssetDto(existing));
        }

        var usedBytes = await GetUsedBytesAsync(currentUserId, cancellationToken);
        if (usedBytes + request.SizeBytes > MediaLimits.MaxUserStorageBytes)
        {
            return OperationResult<MediaAssetDto>.Failure(ErrorCodes.MediaQuotaExceeded);
        }

        var resourceType = ParseResourceType(resourceTypeName);
        var sanitizedFilename = isEncryptedMedia ? "encrypted.cenc" : SanitizeFilename(request.OriginalFilename);

        var asset = new MediaAsset
        {
            OwnerId = currentUserId,
            Provider = provider,
            ProviderPublicId = request.ProviderPublicId,
            Url = request.Url,
            ThumbnailUrl = isEncryptedMedia ? null : request.ThumbnailUrl,
            ResourceType = resourceType,
            MimeType = normalizedMime,
            OriginalFilename = sanitizedFilename,
            SizeBytes = request.SizeBytes,
            Width = isEncryptedMedia ? null : request.Width,
            Height = isEncryptedMedia ? null : request.Height,
            DurationSeconds = isEncryptedMedia ? null : request.DurationSeconds,
            Context = ParseContext(request.Context),
            IsEncrypted = isEncryptedMedia
        };

        _db.MediaAssets.Add(asset);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return OperationResult<MediaAssetDto>.Failure(ErrorCodes.ValidationFailed);
        }

        return OperationResult<MediaAssetDto>.Success(ToAssetDto(asset));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<MyMediaItemDto>>> GetMyMediaAsync(
        Guid currentUserId,
        string? resourceType,
        string? context,
        string? search,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = _db.MediaAssets
            .AsNoTracking()
            .Where(m => m.OwnerId == currentUserId && m.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(resourceType) &&
            !string.Equals(resourceType, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (!Enum.TryParse<MediaResourceType>(resourceType, ignoreCase: true, out var parsedType))
            {
                return OperationResult<PagedList<MyMediaItemDto>>.Failure(ErrorCodes.ValidationFailed);
            }

            query = query.Where(m => m.ResourceType == parsedType);
        }

        if (!string.IsNullOrWhiteSpace(context) &&
            !string.Equals(context, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (!Enum.TryParse<MediaContext>(context, ignoreCase: true, out var parsedContext))
            {
                return OperationResult<PagedList<MyMediaItemDto>>.Failure(ErrorCodes.ValidationFailed);
            }

            query = query.Where(m => m.Context == parsedContext);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            var escaped = trimmed.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            query = query.Where(m => m.OriginalFilename != null && EF.Functions.ILike(m.OriginalFilename, $"%{escaped}%", "\\"));
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            var decoded = CursorCodec.TryDecode(cursor);
            if (decoded is null)
            {
                return OperationResult<PagedList<MyMediaItemDto>>.Failure(ErrorCodes.ValidationFailed);
            }

            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(m => m.CreatedAt < cursorCreatedAt ||
                                     (m.CreatedAt == cursorCreatedAt && m.Id.CompareTo(cursorId) < 0));
        }

        var pageSize = Math.Clamp(limit, 1, 50);
        var rows = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(pageSize + 1)
            .Select(m => new MyMediaItemDto(
                m.Id,
                m.Url,
                m.ThumbnailUrl,
                m.ResourceType.ToString(),
                m.MimeType,
                m.OriginalFilename,
                m.SizeBytes,
                m.Width,
                m.Height,
                m.DurationSeconds,
                m.Context.ToString(),
                m.CreatedAt,
                m.IsEncrypted))
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var items = hasMore ? rows.Take(pageSize).ToList() : rows;
        var nextCursor = hasMore && items.Count > 0
            ? CursorCodec.Encode(items[^1].CreatedAt, items[^1].Id)
            : null;

        return OperationResult<PagedList<MyMediaItemDto>>.Success(
            new PagedList<MyMediaItemDto>(items, nextCursor, hasMore));
    }

    /// <inheritdoc />
    public async Task<OperationResult<MediaUsageDto>> GetUsageAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var grouped = await _db.MediaAssets
            .AsNoTracking()
            .Where(m => m.OwnerId == currentUserId && m.DeletedAt == null)
            .GroupBy(m => m.ResourceType)
            .Select(g => new
            {
                ResourceType = g.Key,
                Bytes = g.Sum(x => x.SizeBytes),
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        long imageBytes = 0;
        long videoBytes = 0;
        long fileBytes = 0;
        var totalCount = 0;

        foreach (var row in grouped)
        {
            totalCount += row.Count;
            switch (row.ResourceType)
            {
                case MediaResourceType.Image:
                    imageBytes = row.Bytes;
                    break;
                case MediaResourceType.Video:
                    videoBytes = row.Bytes;
                    break;
                case MediaResourceType.File:
                    fileBytes = row.Bytes;
                    break;
            }
        }

        var totalBytes = imageBytes + videoBytes + fileBytes;
        return OperationResult<MediaUsageDto>.Success(new MediaUsageDto(
            totalBytes,
            MediaLimits.MaxUserStorageBytes,
            imageBytes,
            videoBytes,
            fileBytes,
            totalCount));
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> DeleteAsync(
        Guid currentUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await _db.MediaAssets
            .FirstOrDefaultAsync(m => m.Id == mediaId && m.DeletedAt == null, cancellationToken);

        if (asset is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.MediaNotFound);
        }

        if (asset.OwnerId != currentUserId)
        {
            return OperationResult<bool>.Failure(ErrorCodes.MediaNotOwned);
        }

        asset.DeletedAt = DateTimeOffset.UtcNow;

        // Gỡ media khỏi các album (và ảnh bìa) thuộc người dùng để không còn liên kết trỏ tới tệp đã xóa.
        var affectedAlbums = await _db.Albums
            .Where(a => a.OwnerId == currentUserId && a.CoverMediaId == mediaId)
            .ToListAsync(cancellationToken);

        foreach (var album in affectedAlbums)
        {
            album.CoverMediaId = null;
        }

        var albumItems = await _db.AlbumItems
            .Where(i => i.MediaId == mediaId && i.Album.OwnerId == currentUserId)
            .ToListAsync(cancellationToken);

        if (albumItems.Count > 0)
        {
            _db.AlbumItems.RemoveRange(albumItems);
        }

        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    private async Task<long> GetUsedBytesAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.MediaAssets
            .AsNoTracking()
            .Where(m => m.OwnerId == userId && m.DeletedAt == null)
            .SumAsync(m => (long?)m.SizeBytes, cancellationToken) ?? 0L;

    private static MediaAssetDto ToAssetDto(MediaAsset asset) =>
        new(
            asset.Id,
            asset.Url,
            asset.ThumbnailUrl,
            asset.Width,
            asset.Height,
            asset.ResourceType.ToString(),
            asset.MimeType,
            asset.OriginalFilename,
            asset.SizeBytes,
            asset.DurationSeconds,
            asset.IsEncrypted);

    private static string? SanitizeFilename(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var trimmed = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        return trimmed.Length <= 255 ? trimmed : trimmed[..255];
    }

    private static MediaProvider ParseProvider(string value) =>
        Enum.TryParse<MediaProvider>(value, ignoreCase: true, out var provider) ? provider : MediaProvider.Cloudinary;

    private static MediaContext ParseContext(string value) =>
        Enum.TryParse<MediaContext>(value, ignoreCase: true, out var context) ? context : MediaContext.Post;

    private static MediaResourceType ParseResourceType(string value) =>
        Enum.TryParse<MediaResourceType>(value, ignoreCase: true, out var type) ? type : MediaResourceType.Image;
}
