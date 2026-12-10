// Entity ánh xạ bảng `ai_usage_logs` (docs/03_database_design.md mục 3.8).
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Nhật ký lượt gọi AI theo ngày dùng để kiểm soát hạn mức và theo dõi token.</summary>
public class AiUsageLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public AiFeature Feature { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;

    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }

    public AiUsageStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
