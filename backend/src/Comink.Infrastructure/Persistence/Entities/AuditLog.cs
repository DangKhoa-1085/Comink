// Entity ánh xạ bảng `audit_logs` (docs/03_database_design.md mục 3.6).
using System.Net;
using Comink.Infrastructure.Identity;

namespace Comink.Infrastructure.Persistence.Entities;

/// <summary>Nhật ký hành động quản trị (chỉ thêm mới, không sửa hoặc xóa).</summary>
public class AuditLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AdminId { get; set; }
    public ApplicationUser Admin { get; set; } = null!;

    public string Action { get; set; } = string.Empty;
    public string? TargetType { get; set; }
    public Guid? TargetId { get; set; }

    /// <summary>Thông tin bổ sung lưu ở dạng JSON (<c>jsonb</c>).</summary>
    public string? Details { get; set; }

    /// <summary>Địa chỉ IP thực hiện thao tác (<c>inet</c>).</summary>
    public IPAddress? IpAddress { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
