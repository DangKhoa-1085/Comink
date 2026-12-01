// Entity ánh xạ bảng `blocks` (docs/03_database_design.md mục 3.2).
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>
/// Quan hệ chặn một chiều: <see cref="BlockerId"/> chặn <see cref="BlockedId"/>.
/// Xóa cứng khi bỏ chặn.
/// </summary>
public class Block
{
    public Guid BlockerId { get; set; }
    public ApplicationUser Blocker { get; set; } = null!;

    public Guid BlockedId { get; set; }
    public ApplicationUser Blocked { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
