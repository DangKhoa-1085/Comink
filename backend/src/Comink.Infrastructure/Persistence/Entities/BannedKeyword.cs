// Entity ánh xạ bảng `banned_keywords` (docs/03_database_design.md mục 3.6).
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Từ khóa kiểm duyệt nội dung (tự động gắn cờ hoặc chặn đăng).</summary>
public class BannedKeyword
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Từ khóa đã chuẩn hóa (chữ thường, bỏ dấu).</summary>
    public string Keyword { get; set; } = string.Empty;

    public KeywordAction Action { get; set; } = KeywordAction.Flag;

    public Guid? CreatedBy { get; set; }
    public ApplicationUser? Creator { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
