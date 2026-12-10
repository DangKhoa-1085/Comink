// Kiểm duyệt nội dung bằng danh sách từ khóa `banned_keywords` (Flag / Block).
using Comink.Application.Admin.Abstractions;
using Comink.Domain.Admin;
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Admin;

/// <summary>Quét văn bản qua từ khóa kiểm duyệt và tự động gắn cờ báo cáo khi cần.</summary>
public class ContentModerationService : IContentModerationService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;

    public ContentModerationService(ApplicationDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<ContentModerationEvaluation> EvaluateAsync(
        string? content,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return new ContentModerationEvaluation(null, []);
        }

        var keywords = await _db.BannedKeywords
            .AsNoTracking()
            .OrderBy(k => k.CreatedAt)
            .Select(k => new { k.Keyword, k.Action })
            .ToListAsync(cancellationToken);

        if (keywords.Count == 0)
        {
            return new ContentModerationEvaluation(null, []);
        }

        var pairs = keywords.Select(k => (k.Keyword, k.Action)).ToList();
        var (action, matched) = ModerationRules.EvaluateContent(content, pairs);
        return new ContentModerationEvaluation(action, matched);
    }

    public async Task CreateAutoFlagReportAsync(
        ReportTargetType targetType,
        Guid targetId,
        Guid targetOwnerId,
        IReadOnlyList<string> matchedKeywords,
        CancellationToken cancellationToken = default)
    {
        if (matchedKeywords.Count == 0)
        {
            return;
        }

        // Tìm một tài khoản Admin làm đại diện gắn cờ tự động; nếu chưa seed admin thì bỏ qua.
        var systemAdminId = await (
            from ur in _db.UserRoles
            join r in _db.Roles on ur.RoleId equals r.Id
            where r.Name == "Admin"
            select ur.UserId
        ).FirstOrDefaultAsync(cancellationToken);

        if (systemAdminId == Guid.Empty)
        {
            return;
        }

        var alreadyFlagged = await _db.Reports.AnyAsync(
            r => r.ReporterId == systemAdminId &&
                 r.TargetType == targetType &&
                 r.TargetId == targetId,
            cancellationToken);

        if (alreadyFlagged)
        {
            return;
        }

        var summary = string.Join(", ", matchedKeywords.Distinct());
        if (summary.Length > 850)
        {
            summary = summary[..850];
        }

        _db.Reports.Add(new Report
        {
            ReporterId = systemAdminId,
            TargetType = targetType,
            TargetId = targetId,
            TargetOwnerId = targetOwnerId,
            Reason = ReportReason.Inappropriate,
            Description = $"[Auto-Flag] Khớp từ khóa kiểm duyệt: {summary}",
            Status = ReportStatus.Pending,
            CreatedAt = _timeProvider.GetUtcNow()
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
