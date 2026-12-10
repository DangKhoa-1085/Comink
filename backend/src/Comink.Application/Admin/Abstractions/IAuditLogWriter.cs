// Giao diện ghi nhật ký quản trị append-only (audit_logs).
namespace Comink.Application.Admin.Abstractions;

/// <summary>Ghi nhận mọi thao tác quản trị nhạy cảm vào bảng <c>audit_logs</c>.</summary>
public interface IAuditLogWriter
{
    Task WriteAsync(
        Guid adminId,
        string action,
        string? targetType,
        Guid? targetId,
        object? details,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
