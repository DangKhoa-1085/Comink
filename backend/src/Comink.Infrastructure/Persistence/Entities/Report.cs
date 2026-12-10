// Entity ánh xạ bảng `reports` (docs/03_database_design.md mục 3.6).
using Comink.Domain.Enums;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Báo cáo vi phạm do người dùng gửi hoặc hệ thống tự động gắn cờ.</summary>
public class Report
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ReporterId { get; set; }
    public ApplicationUser Reporter { get; set; } = null!;

    public ReportTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }

    public Guid? TargetOwnerId { get; set; }
    public ApplicationUser? TargetOwner { get; set; }

    public ReportReason Reason { get; set; }
    public string? Description { get; set; }

    public ReportStatus Status { get; set; } = ReportStatus.Pending;

    public Guid? HandledBy { get; set; }
    public ApplicationUser? Handler { get; set; }
    public DateTimeOffset? HandledAt { get; set; }
    public string? ResolutionNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
