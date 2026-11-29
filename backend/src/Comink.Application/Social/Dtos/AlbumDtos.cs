// DTO và giới hạn của nhóm Album ảnh/video ([NC] mục 3.4).
namespace Comink.Application.Social.Dtos;

/// <summary>Giới hạn nghiệp vụ của album.</summary>
public static class AlbumLimits
{
    public const int MaxTitleLength = 100;
    public const int MaxDescriptionLength = 500;
    public const int MaxItemsPerBatch = 20;
}

/// <summary>Yêu cầu tạo album mới.</summary>
public record CreateAlbumRequest(
    string Title,
    string? Description,
    string? Visibility);

/// <summary>Yêu cầu cập nhật thông tin hoặc ảnh bìa album.</summary>
public record UpdateAlbumRequest(
    string? Title,
    string? Description,
    string? Visibility,
    Guid? CoverMediaId);

/// <summary>Yêu cầu thêm ảnh hoặc video vào album (chỉ hỗ trợ Image/Video).</summary>
public record AddAlbumItemsRequest(IReadOnlyList<Guid> MediaIds);

/// <summary>Thông tin tóm tắt của một album trên lưới hồ sơ.</summary>
public record AlbumSummaryDto(
    Guid Id,
    Guid OwnerId,
    string Title,
    string? Description,
    string Visibility,
    Guid? CoverMediaId,
    string? CoverUrl,
    int ItemCount,
    bool IsMine,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Một ảnh hoặc video nằm trong album.</summary>
public record AlbumItemDto(
    Guid MediaId,
    string Url,
    string? ThumbnailUrl,
    string ResourceType,
    string MimeType,
    string? OriginalFilename,
    long SizeBytes,
    int? Width,
    int? Height,
    decimal? DurationSeconds,
    short SortOrder,
    DateTimeOffset AddedAt);

/// <summary>Chi tiết một album kèm danh sách ảnh/video bên trong.</summary>
public record AlbumDetailDto(
    Guid Id,
    Guid OwnerId,
    string Title,
    string? Description,
    string Visibility,
    Guid? CoverMediaId,
    string? CoverUrl,
    bool IsMine,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<AlbumItemDto> Items);
