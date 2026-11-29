// Entity ánh xạ bảng `albums` và `album_items` (docs/03_database_design.md mục 3.5).
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Album gom ảnh/video của người dùng theo phạm vi hiển thị.</summary>
public class Album
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OwnerId { get; set; }
    public ApplicationUser Owner { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    public Visibility Visibility { get; set; } = Visibility.Friends;

    public Guid? CoverMediaId { get; set; }
    public MediaAsset? CoverMedia { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<AlbumItem> Items { get; set; } = new List<AlbumItem>();
}

/// <summary>Bảng nối giữa album và tài sản ảnh/video.</summary>
public class AlbumItem
{
    public Guid AlbumId { get; set; }
    public Album Album { get; set; } = null!;

    public Guid MediaId { get; set; }
    public MediaAsset Media { get; set; } = null!;

    public short SortOrder { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}
