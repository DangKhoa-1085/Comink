// Nghiệp vụ người dùng gửi báo cáo vi phạm (bài viết, bình luận, tin nhắn, tài khoản).
using Comink.Application.Admin.Abstractions;
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Admin;

/// <summary>Xác thực đối tượng bị báo cáo, chống tự báo cáo / báo cáo trùng và lưu vào `reports`.</summary>
public class ReportService : IReportService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;

    public ReportService(ApplicationDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<OperationResult<AdminReportItemDto>> CreateReportAsync(
        Guid reporterId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var resolvedTarget = await ResolveTargetAsync(reporterId, request.TargetType, request.TargetId, cancellationToken);
        if (resolvedTarget is null)
        {
            return OperationResult<AdminReportItemDto>.Failure(ErrorCodes.ReportTargetNotFound);
        }

        if (resolvedTarget.OwnerId == reporterId)
        {
            return OperationResult<AdminReportItemDto>.Failure(ErrorCodes.ReportCannotReportSelf);
        }

        var duplicate = await _db.Reports.AnyAsync(
            r => r.ReporterId == reporterId &&
                 r.TargetType == request.TargetType &&
                 r.TargetId == request.TargetId,
            cancellationToken);

        if (duplicate)
        {
            return OperationResult<AdminReportItemDto>.Failure(ErrorCodes.ReportAlreadyExists);
        }

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();

        var report = new Report
        {
            ReporterId = reporterId,
            TargetType = request.TargetType,
            TargetId = request.TargetId,
            TargetOwnerId = resolvedTarget.OwnerId,
            Reason = request.Reason,
            Description = description,
            Status = ReportStatus.Pending,
            CreatedAt = _timeProvider.GetUtcNow()
        };

        _db.Reports.Add(report);
        await _db.SaveChangesAsync(cancellationToken);

        var reporter = await _db.Users
            .AsNoTracking()
            .Include(u => u.Profile)
            .FirstAsync(u => u.Id == reporterId, cancellationToken);

        var owner = resolvedTarget.OwnerId.HasValue
            ? await _db.Users.AsNoTracking().Include(u => u.Profile).FirstOrDefaultAsync(u => u.Id == resolvedTarget.OwnerId.Value, cancellationToken)
            : null;

        var dto = new AdminReportItemDto(
            report.Id,
            new AdminAuthorDto(reporter.Id, reporter.UserName ?? string.Empty, reporter.Profile?.DisplayName ?? string.Empty, reporter.AccountStatus),
            report.TargetType.ToString(),
            report.TargetId,
            owner is null
                ? null
                : new AdminAuthorDto(owner.Id, owner.UserName ?? string.Empty, owner.Profile?.DisplayName ?? string.Empty, owner.AccountStatus),
            resolvedTarget.Preview,
            resolvedTarget.Status,
            report.Reason.ToString(),
            report.Description,
            report.Status.ToString(),
            Handler: null,
            HandledAt: null,
            ResolutionNote: null,
            report.CreatedAt);

        return OperationResult<AdminReportItemDto>.Success(dto);
    }

    private sealed record ResolvedTarget(Guid? OwnerId, string? Preview, string? Status);

    private async Task<ResolvedTarget?> ResolveTargetAsync(
        Guid viewerId,
        ReportTargetType targetType,
        Guid targetId,
        CancellationToken cancellationToken)
    {
        switch (targetType)
        {
            case ReportTargetType.User:
            {
                var targetUser = await _db.Users
                    .AsNoTracking()
                    .Include(u => u.Profile)
                    .FirstOrDefaultAsync(u => u.Id == targetId, cancellationToken);
                if (targetUser is null)
                {
                    return null;
                }

                return new ResolvedTarget(
                    targetUser.Id,
                    targetUser.Profile?.DisplayName ?? targetUser.UserName,
                    targetUser.AccountStatus);
            }

            case ReportTargetType.Post:
            {
                var post = await PostAccess.FindVisiblePostAsync(_db, viewerId, targetId, tracked: false, cancellationToken);
                if (post is null)
                {
                    return null;
                }

                return new ResolvedTarget(
                    post.AuthorId,
                    TrimPreview(post.Content),
                    post.Status.ToString());
            }

            case ReportTargetType.Comment:
            {
                var comment = await _db.Comments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == targetId && c.DeletedAt == null && c.Status == ContentStatus.Active, cancellationToken);
                if (comment is null)
                {
                    return null;
                }

                var post = await PostAccess.FindVisiblePostAsync(_db, viewerId, comment.PostId, tracked: false, cancellationToken);
                if (post is null)
                {
                    return null;
                }

                return new ResolvedTarget(
                    comment.AuthorId,
                    TrimPreview(comment.Content),
                    comment.Status.ToString());
            }

            case ReportTargetType.Message:
            {
                var msg = await _db.Messages
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.Id == targetId && m.DeletedAt == null, cancellationToken);
                if (msg is null)
                {
                    return null;
                }

                var isMember = await _db.ConversationMembers.AnyAsync(
                    m => m.ConversationId == msg.ConversationId && m.UserId == viewerId && m.LeftAt == null,
                    cancellationToken);
                if (!isMember)
                {
                    return null;
                }

                return new ResolvedTarget(
                    msg.SenderId,
                    TrimPreview(msg.Content),
                    msg.Type.ToString());
            }

            default:
                return null;
        }
    }

    private static string? TrimPreview(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= 140 ? trimmed : $"{trimmed[..140]}...";
    }
}
