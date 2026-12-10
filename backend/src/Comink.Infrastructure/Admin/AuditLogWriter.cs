// Ghi nhật ký quản trị append-only vào bảng `audit_logs`.
using System.Net;
using System.Text.Json;
using Comink.Application.Admin.Abstractions;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;

namespace Comink.Infrastructure.Admin;

/// <summary>Cài đặt <see cref="IAuditLogWriter"/> lưu bản ghi vào <c>audit_logs</c>.</summary>
public class AuditLogWriter : IAuditLogWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;

    public AuditLogWriter(ApplicationDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task WriteAsync(
        Guid adminId,
        string action,
        string? targetType,
        Guid? targetId,
        object? details,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        IPAddress? parsedIp = null;
        if (!string.IsNullOrWhiteSpace(ipAddress) && IPAddress.TryParse(ipAddress.Trim(), out var candidate))
        {
            parsedIp = candidate;
        }

        string? serializedDetails = details switch
        {
            null => null,
            string raw => raw,
            _ => JsonSerializer.Serialize(details, SerializerOptions)
        };

        _db.AuditLogs.Add(new AuditLog
        {
            AdminId = adminId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Details = serializedDetails,
            IpAddress = parsedIp,
            CreatedAt = _timeProvider.GetUtcNow()
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
