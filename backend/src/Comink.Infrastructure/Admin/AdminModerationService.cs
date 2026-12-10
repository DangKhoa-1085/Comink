// Dịch vụ quản trị & kiểm duyệt nâng cao: Dashboard, bài viết, bình luận, báo cáo, nhật ký, từ khóa cấm.
using Comink.Application.Admin.Abstractions;
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using Comink.Application.Notifications.Abstractions;
using Comink.Domain.Admin;
using Comink.Domain.Enums;
using Comink.Domain.Social;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Comink.Infrastructure.Admin;

/// <summary>Cài đặt đầy đủ các nghiệp vụ quản trị & kiểm duyệt nâng cao (Đợt 2).</summary>
public class AdminModerationService : IAdminModerationService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditLogWriter _auditLogWriter;
    private readonly IAdminService _adminService;
    private readonly INotificationService? _notificationService;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdminModerationService> _logger;

    public AdminModerationService(
        ApplicationDbContext db,
        IAuditLogWriter auditLogWriter,
        IAdminService adminService,
        TimeProvider timeProvider,
        ILogger<AdminModerationService> logger,
        INotificationService? notificationService = null)
    {
        _db = db;
        _auditLogWriter = auditLogWriter;
        _adminService = adminService;
        _timeProvider = timeProvider;
        _logger = logger;
        _notificationService = notificationService;
    }

    public async Task<OperationResult<AdminDashboardDto>> GetDashboardAsync(
        int days = 14,
        CancellationToken cancellationToken = default)
    {
        var windowDays = Math.Clamp(days, 1, 90);
        var today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var fromDate = today.AddDays(-(windowDays - 1));

        var totalUsers = await _db.Users.CountAsync(cancellationToken);
        var activeUsers = await _db.Users.CountAsync(u => u.AccountStatus == AdminUserRules.ActiveStatus, cancellationToken);
        var lockedUsers = await _db.Users.CountAsync(u => u.AccountStatus == AdminUserRules.LockedStatus, cancellationToken);
        var totalPosts = await _db.Posts.CountAsync(p => p.DeletedAt == null, cancellationToken);
        var hiddenPosts = await _db.Posts.CountAsync(p => p.DeletedAt == null && p.Status == ContentStatus.Hidden, cancellationToken);
        var totalComments = await _db.Comments.CountAsync(c => c.DeletedAt == null, cancellationToken);
        var hiddenComments = await _db.Comments.CountAsync(c => c.DeletedAt == null && c.Status == ContentStatus.Hidden, cancellationToken);
        var pendingReports = await _db.Reports.CountAsync(r => r.Status == ReportStatus.Pending, cancellationToken);
        var totalMessages = await _db.Messages.CountAsync(m => m.DeletedAt == null, cancellationToken);
        var totalCalls = await _db.Calls.CountAsync(cancellationToken);
        var activeKeywords = await _db.BannedKeywords.CountAsync(cancellationToken);

        var overview = new AdminOverviewStats(
            totalUsers,
            activeUsers,
            lockedUsers,
            totalPosts,
            hiddenPosts,
            totalComments,
            hiddenComments,
            pendingReports,
            totalMessages,
            totalCalls,
            activeKeywords);

        var savedStats = await _db.DailyStats
            .AsNoTracking()
            .Where(s => s.StatDate >= fromDate && s.StatDate <= today)
            .ToDictionaryAsync(s => s.StatDate, cancellationToken);

        // Những ngày chưa có trong daily_stats (và ngày hôm nay để luôn cập nhật real-time) được tổng hợp trực tiếp.
        var missingDates = Enumerable.Range(0, windowDays)
            .Select(offset => fromDate.AddDays(offset))
            .Where(date => date == today || !savedStats.ContainsKey(date))
            .ToHashSet();

        if (missingDates.Count > 0)
        {
            var computed = await ComputeDailyStatsMapAsync(fromDate, today, cancellationToken);
            foreach (var date in missingDates)
            {
                if (computed.TryGetValue(date, out var row))
                {
                    savedStats[date] = row;
                }
            }
        }

        var series = Enumerable.Range(0, windowDays)
            .Select(offset =>
            {
                var date = fromDate.AddDays(offset);
                return savedStats.TryGetValue(date, out var row)
                    ? new DailyStatDto(
                        row.StatDate,
                        row.NewUsers,
                        row.ActiveUsers,
                        row.NewPosts,
                        row.NewComments,
                        row.NewMessages,
                        row.CallsCount,
                        row.ReportsCount)
                    : new DailyStatDto(date, 0, 0, 0, 0, 0, 0, 0);
            })
            .ToList();

        return OperationResult<AdminDashboardDto>.Success(new AdminDashboardDto(overview, series));
    }

    public async Task<OperationResult<int>> RebuildDailyStatsAsync(
        int days = 30,
        CancellationToken cancellationToken = default)
    {
        var windowDays = Math.Clamp(days, 1, 90);
        var today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var fromDate = today.AddDays(-(windowDays - 1));

        var computed = await ComputeDailyStatsMapAsync(fromDate, today, cancellationToken);
        var existing = await _db.DailyStats
            .Where(d => d.StatDate >= fromDate && d.StatDate <= today)
            .ToDictionaryAsync(d => d.StatDate, cancellationToken);

        var updatedCount = 0;
        for (var i = 0; i < windowDays; i++)
        {
            var date = fromDate.AddDays(i);
            var snapshot = computed.GetValueOrDefault(date) ?? new DailyStat { StatDate = date };

            if (existing.TryGetValue(date, out var row))
            {
                row.NewUsers = snapshot.NewUsers;
                row.ActiveUsers = snapshot.ActiveUsers;
                row.NewPosts = snapshot.NewPosts;
                row.NewComments = snapshot.NewComments;
                row.NewMessages = snapshot.NewMessages;
                row.CallsCount = snapshot.CallsCount;
                row.ReportsCount = snapshot.ReportsCount;
            }
            else
            {
                _db.DailyStats.Add(snapshot);
            }

            updatedCount++;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<int>.Success(updatedCount);
    }

    public async Task<OperationResult<PagedList<AdminPostItemDto>>> ListPostsAsync(
        string? search,
        ContentStatus? status,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = Math.Clamp(limit, 1, 50);
        var decoded = CursorCodec.TryDecode(cursor);

        var query = _db.Posts
            .AsNoTracking()
            .Include(p => p.Author)
            .ThenInclude(a => a.Profile)
            .Include(p => p.Media)
            .Where(p => p.DeletedAt == null);

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                (p.Content != null && p.Content.ToLower().Contains(term)) ||
                (p.Author.UserName != null && p.Author.UserName.ToLower().Contains(term)) ||
                (p.Author.Profile != null && p.Author.Profile.DisplayName.ToLower().Contains(term)));
        }

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(p =>
                p.CreatedAt < cursorCreatedAt ||
                (p.CreatedAt == cursorCreatedAt && p.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var page = hasMore ? rows.Take(pageSize).ToList() : rows;

        var postIds = page.Select(p => p.Id).ToList();
        var reportCounts = postIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.Reports
                .AsNoTracking()
                .Where(r => r.TargetType == ReportTargetType.Post && postIds.Contains(r.TargetId))
                .GroupBy(r => r.TargetId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var items = page
            .Select(p => ToPostDto(p, reportCounts.GetValueOrDefault(p.Id)))
            .ToList();

        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return OperationResult<PagedList<AdminPostItemDto>>.Success(
            new PagedList<AdminPostItemDto>(items, nextCursor, hasMore));
    }

    public async Task<OperationResult<AdminPostItemDto>> HidePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts
            .Include(p => p.Author)
            .ThenInclude(a => a.Profile)
            .Include(p => p.Media)
            .FirstOrDefaultAsync(p => p.Id == postId && p.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return OperationResult<AdminPostItemDto>.Failure(ErrorCodes.PostNotFound);
        }

        var normalizedReason = NormalizeReason(reason);
        if (post.Status != ContentStatus.Hidden)
        {
            var previousStatus = post.Status.ToString();
            post.Status = ContentStatus.Hidden;
            post.UpdatedAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLogWriter.WriteAsync(
                adminId,
                "Post.Hide",
                "Post",
                post.Id,
                new { previousStatus, newStatus = "Hidden", reason = normalizedReason, authorId = post.AuthorId },
                ipAddress,
                cancellationToken);

            await NotifyOwnerAsync(
                post.AuthorId,
                adminId,
                "Post",
                post.Id,
                "Nội dung của bạn đã bị ẩn",
                normalizedReason ?? "Bài viết của bạn đã bị quản trị viên ẩn do vi phạm quy định.",
                cancellationToken);
        }

        var reportCount = await _db.Reports.CountAsync(
            r => r.TargetType == ReportTargetType.Post && r.TargetId == post.Id,
            cancellationToken);

        return OperationResult<AdminPostItemDto>.Success(ToPostDto(post, reportCount));
    }

    public async Task<OperationResult<AdminPostItemDto>> RestorePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts
            .Include(p => p.Author)
            .ThenInclude(a => a.Profile)
            .Include(p => p.Media)
            .FirstOrDefaultAsync(p => p.Id == postId && p.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return OperationResult<AdminPostItemDto>.Failure(ErrorCodes.PostNotFound);
        }

        var normalizedReason = NormalizeReason(reason);
        if (post.Status != ContentStatus.Active)
        {
            var previousStatus = post.Status.ToString();
            post.Status = ContentStatus.Active;
            post.UpdatedAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLogWriter.WriteAsync(
                adminId,
                "Post.Restore",
                "Post",
                post.Id,
                new { previousStatus, newStatus = "Active", reason = normalizedReason, authorId = post.AuthorId },
                ipAddress,
                cancellationToken);
        }

        var reportCount = await _db.Reports.CountAsync(
            r => r.TargetType == ReportTargetType.Post && r.TargetId == post.Id,
            cancellationToken);

        return OperationResult<AdminPostItemDto>.Success(ToPostDto(post, reportCount));
    }

    public async Task<OperationResult<bool>> DeletePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.DeletedAt == null, cancellationToken);
        if (post is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.PostNotFound);
        }

        var now = _timeProvider.GetUtcNow();
        post.DeletedAt = now;
        post.UpdatedAt = now;

        if (post.SharedPostId is not null)
        {
            var original = await _db.Posts.FirstOrDefaultAsync(p => p.Id == post.SharedPostId.Value, cancellationToken);
            if (original is not null)
            {
                original.ShareCount = FriendshipRules.Decrement(original.ShareCount);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        var normalizedReason = NormalizeReason(reason);
        await _auditLogWriter.WriteAsync(
            adminId,
            "Post.Delete",
            "Post",
            post.Id,
            new { reason = normalizedReason, authorId = post.AuthorId },
            ipAddress,
            cancellationToken);

        await NotifyOwnerAsync(
            post.AuthorId,
            adminId,
            "Post",
            post.Id,
            "Bài viết của bạn đã bị gỡ",
            normalizedReason ?? "Bài viết của bạn đã bị quản trị viên gỡ bỏ do vi phạm quy định.",
            cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    public async Task<OperationResult<PagedList<AdminCommentItemDto>>> ListCommentsAsync(
        string? search,
        ContentStatus? status,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = Math.Clamp(limit, 1, 50);
        var decoded = CursorCodec.TryDecode(cursor);

        var query = _db.Comments
            .AsNoTracking()
            .Include(c => c.Author)
            .ThenInclude(a => a.Profile)
            .Where(c => c.DeletedAt == null);

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.Content.ToLower().Contains(term) ||
                (c.Author.UserName != null && c.Author.UserName.ToLower().Contains(term)) ||
                (c.Author.Profile != null && c.Author.Profile.DisplayName.ToLower().Contains(term)));
        }

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(c =>
                c.CreatedAt < cursorCreatedAt ||
                (c.CreatedAt == cursorCreatedAt && c.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var page = hasMore ? rows.Take(pageSize).ToList() : rows;

        var commentIds = page.Select(c => c.Id).ToList();
        var reportCounts = commentIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.Reports
                .AsNoTracking()
                .Where(r => r.TargetType == ReportTargetType.Comment && commentIds.Contains(r.TargetId))
                .GroupBy(r => r.TargetId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var items = page
            .Select(c => ToCommentDto(c, reportCounts.GetValueOrDefault(c.Id)))
            .ToList();

        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return OperationResult<PagedList<AdminCommentItemDto>>.Success(
            new PagedList<AdminCommentItemDto>(items, nextCursor, hasMore));
    }

    public async Task<OperationResult<AdminCommentItemDto>> HideCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var comment = await _db.Comments
            .Include(c => c.Author)
            .ThenInclude(a => a.Profile)
            .FirstOrDefaultAsync(c => c.Id == commentId && c.DeletedAt == null, cancellationToken);

        if (comment is null)
        {
            return OperationResult<AdminCommentItemDto>.Failure(ErrorCodes.CommentNotFound);
        }

        var normalizedReason = NormalizeReason(reason);
        if (comment.Status != ContentStatus.Hidden)
        {
            var previousStatus = comment.Status.ToString();
            comment.Status = ContentStatus.Hidden;
            comment.UpdatedAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLogWriter.WriteAsync(
                adminId,
                "Comment.Hide",
                "Comment",
                comment.Id,
                new { previousStatus, newStatus = "Hidden", reason = normalizedReason, authorId = comment.AuthorId },
                ipAddress,
                cancellationToken);
        }

        var reportCount = await _db.Reports.CountAsync(
            r => r.TargetType == ReportTargetType.Comment && r.TargetId == comment.Id,
            cancellationToken);

        return OperationResult<AdminCommentItemDto>.Success(ToCommentDto(comment, reportCount));
    }

    public async Task<OperationResult<AdminCommentItemDto>> RestoreCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var comment = await _db.Comments
            .Include(c => c.Author)
            .ThenInclude(a => a.Profile)
            .FirstOrDefaultAsync(c => c.Id == commentId && c.DeletedAt == null, cancellationToken);

        if (comment is null)
        {
            return OperationResult<AdminCommentItemDto>.Failure(ErrorCodes.CommentNotFound);
        }

        var normalizedReason = NormalizeReason(reason);
        if (comment.Status != ContentStatus.Active)
        {
            var previousStatus = comment.Status.ToString();
            comment.Status = ContentStatus.Active;
            comment.UpdatedAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLogWriter.WriteAsync(
                adminId,
                "Comment.Restore",
                "Comment",
                comment.Id,
                new { previousStatus, newStatus = "Active", reason = normalizedReason, authorId = comment.AuthorId },
                ipAddress,
                cancellationToken);
        }

        var reportCount = await _db.Reports.CountAsync(
            r => r.TargetType == ReportTargetType.Comment && r.TargetId == comment.Id,
            cancellationToken);

        return OperationResult<AdminCommentItemDto>.Success(ToCommentDto(comment, reportCount));
    }

    public async Task<OperationResult<bool>> DeleteCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var comment = await _db.Comments.FirstOrDefaultAsync(
            c => c.Id == commentId && c.DeletedAt == null,
            cancellationToken);

        if (comment is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.CommentNotFound);
        }

        var now = _timeProvider.GetUtcNow();
        comment.DeletedAt = now;
        comment.UpdatedAt = now;

        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == comment.PostId, cancellationToken);
        if (post is not null)
        {
            post.CommentCount = FriendshipRules.Decrement(post.CommentCount);
        }

        if (comment.ParentCommentId is null)
        {
            var replies = await _db.Comments
                .Where(c => c.ParentCommentId == comment.Id && c.DeletedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var reply in replies)
            {
                reply.DeletedAt = now;
                if (post is not null)
                {
                    post.CommentCount = FriendshipRules.Decrement(post.CommentCount);
                }
            }

            comment.ReplyCount = 0;
        }
        else
        {
            var parent = await _db.Comments.FirstOrDefaultAsync(
                c => c.Id == comment.ParentCommentId.Value,
                cancellationToken);
            if (parent is not null)
            {
                parent.ReplyCount = FriendshipRules.Decrement(parent.ReplyCount);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogWriter.WriteAsync(
            adminId,
            "Comment.Delete",
            "Comment",
            comment.Id,
            new { reason = NormalizeReason(reason), authorId = comment.AuthorId },
            ipAddress,
            cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    public async Task<OperationResult<PagedList<AdminReportItemDto>>> ListReportsAsync(
        ReportStatus? status,
        ReportTargetType? targetType,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = Math.Clamp(limit, 1, 50);
        var decoded = CursorCodec.TryDecode(cursor);

        var query = _db.Reports
            .AsNoTracking()
            .Include(r => r.Reporter).ThenInclude(u => u.Profile)
            .Include(r => r.TargetOwner).ThenInclude(u => u!.Profile)
            .Include(r => r.Handler).ThenInclude(u => u!.Profile)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        if (targetType.HasValue)
        {
            query = query.Where(r => r.TargetType == targetType.Value);
        }

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(r =>
                r.CreatedAt < cursorCreatedAt ||
                (r.CreatedAt == cursorCreatedAt && r.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var page = hasMore ? rows.Take(pageSize).ToList() : rows;

        var items = await MapReportDtosAsync(page, cancellationToken);

        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return OperationResult<PagedList<AdminReportItemDto>>.Success(
            new PagedList<AdminReportItemDto>(items, nextCursor, hasMore));
    }

    public async Task<OperationResult<AdminReportItemDto>> HandleReportAsync(
        Guid adminId,
        Guid reportId,
        HandleReportRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var report = await _db.Reports
            .Include(r => r.Reporter).ThenInclude(u => u.Profile)
            .Include(r => r.TargetOwner).ThenInclude(u => u!.Profile)
            .FirstOrDefaultAsync(r => r.Id == reportId, cancellationToken);

        if (report is null)
        {
            return OperationResult<AdminReportItemDto>.Failure(ErrorCodes.ReportNotFound);
        }

        if (!ModerationRules.CanHandleReport(report.Status))
        {
            return OperationResult<AdminReportItemDto>.Failure(ErrorCodes.ReportAlreadyHandled);
        }

        var note = NormalizeReason(request.Note);

        if (request.Decision == ReportResolutionDecision.Resolve)
        {
            switch (request.ContentAction)
            {
                case ReportContentAction.HideContent when report.TargetType == ReportTargetType.Post:
                    await HidePostAsync(adminId, report.TargetId, note, ipAddress, cancellationToken);
                    break;
                case ReportContentAction.HideContent when report.TargetType == ReportTargetType.Comment:
                    await HideCommentAsync(adminId, report.TargetId, note, ipAddress, cancellationToken);
                    break;
                case ReportContentAction.DeleteContent when report.TargetType == ReportTargetType.Post:
                    await DeletePostAsync(adminId, report.TargetId, note, ipAddress, cancellationToken);
                    break;
                case ReportContentAction.DeleteContent when report.TargetType == ReportTargetType.Comment:
                    await DeleteCommentAsync(adminId, report.TargetId, note, ipAddress, cancellationToken);
                    break;
                case ReportContentAction.LockUser when report.TargetOwnerId.HasValue && report.TargetOwnerId.Value != adminId:
                    await _adminService.LockUserAsync(
                        adminId,
                        report.TargetOwnerId.Value,
                        note ?? "Vi phạm quy định cộng đồng",
                        cancellationToken,
                        ipAddress);
                    break;
            }

            report.Status = ReportStatus.Resolved;
        }
        else
        {
            report.Status = ReportStatus.Dismissed;
        }

        report.HandledBy = adminId;
        report.HandledAt = _timeProvider.GetUtcNow();
        report.ResolutionNote = note;
        await _db.SaveChangesAsync(cancellationToken);

        var auditAction = report.Status == ReportStatus.Resolved ? "Report.Resolve" : "Report.Dismiss";
        await _auditLogWriter.WriteAsync(
            adminId,
            auditAction,
            "Report",
            report.Id,
            new
            {
                targetType = report.TargetType.ToString(),
                targetId = report.TargetId,
                contentAction = request.ContentAction.ToString(),
                note
            },
            ipAddress,
            cancellationToken);

        var reloaded = await _db.Reports
            .AsNoTracking()
            .Include(r => r.Reporter).ThenInclude(u => u.Profile)
            .Include(r => r.TargetOwner).ThenInclude(u => u!.Profile)
            .Include(r => r.Handler).ThenInclude(u => u!.Profile)
            .FirstAsync(r => r.Id == report.Id, cancellationToken);

        var mapped = await MapReportDtosAsync([reloaded], cancellationToken);
        return OperationResult<AdminReportItemDto>.Success(mapped[0]);
    }

    public async Task<OperationResult<PagedList<AdminAuditLogDto>>> ListAuditLogsAsync(
        string? actionFilter,
        Guid? adminId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var pageSize = Math.Clamp(limit, 1, 50);
        var decoded = CursorCodec.TryDecode(cursor);

        var query = _db.AuditLogs
            .AsNoTracking()
            .Include(a => a.Admin).ThenInclude(u => u.Profile)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(actionFilter))
        {
            var term = actionFilter.Trim().ToLowerInvariant();
            query = query.Where(a => a.Action.ToLower().Contains(term));
        }

        if (adminId.HasValue)
        {
            query = query.Where(a => a.AdminId == adminId.Value);
        }

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(a =>
                a.CreatedAt < cursorCreatedAt ||
                (a.CreatedAt == cursorCreatedAt && a.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var page = hasMore ? rows.Take(pageSize).ToList() : rows;

        var items = page
            .Select(a => new AdminAuditLogDto(
                a.Id,
                ToAuthor(a.Admin),
                a.Action,
                a.TargetType,
                a.TargetId,
                a.Details,
                a.IpAddress?.ToString(),
                a.CreatedAt))
            .ToList();

        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return OperationResult<PagedList<AdminAuditLogDto>>.Success(
            new PagedList<AdminAuditLogDto>(items, nextCursor, hasMore));
    }

    public async Task<OperationResult<IReadOnlyList<BannedKeywordDto>>> ListKeywordsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _db.BannedKeywords
            .AsNoTracking()
            .Include(k => k.Creator).ThenInclude(u => u!.Profile)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalizedSearch = ModerationRules.NormalizeKeyword(search);
            if (!string.IsNullOrEmpty(normalizedSearch))
            {
                query = query.Where(k => k.Keyword.Contains(normalizedSearch));
            }
        }

        var rows = await query
            .OrderByDescending(k => k.CreatedAt)
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(k => new BannedKeywordDto(
                k.Id,
                k.Keyword,
                k.Action.ToString(),
                k.Creator is null ? null : ToAuthor(k.Creator),
                k.CreatedAt))
            .ToList();

        return OperationResult<IReadOnlyList<BannedKeywordDto>>.Success(items);
    }

    public async Task<OperationResult<BannedKeywordDto>> CreateKeywordAsync(
        Guid adminId,
        CreateBannedKeywordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalized = ModerationRules.NormalizeKeyword(request.Keyword);
        if (string.IsNullOrEmpty(normalized))
        {
            return OperationResult<BannedKeywordDto>.ValidationFailure(new Dictionary<string, string[]>
            {
                ["keyword"] = ["Từ khóa kiểm duyệt không hợp lệ."]
            });
        }

        var exists = await _db.BannedKeywords.AnyAsync(k => k.Keyword == normalized, cancellationToken);
        if (exists)
        {
            return OperationResult<BannedKeywordDto>.Failure(ErrorCodes.ModerationKeywordExists);
        }

        var entity = new BannedKeyword
        {
            Keyword = normalized,
            Action = request.Action,
            CreatedBy = adminId,
            CreatedAt = _timeProvider.GetUtcNow()
        };

        _db.BannedKeywords.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogWriter.WriteAsync(
            adminId,
            "Keyword.Create",
            "BannedKeyword",
            entity.Id,
            new { keyword = entity.Keyword, action = entity.Action.ToString() },
            ipAddress,
            cancellationToken);

        var creator = await _db.Users.AsNoTracking().Include(u => u.Profile)
            .FirstOrDefaultAsync(u => u.Id == adminId, cancellationToken);

        return OperationResult<BannedKeywordDto>.Success(new BannedKeywordDto(
            entity.Id,
            entity.Keyword,
            entity.Action.ToString(),
            creator is null ? null : ToAuthor(creator),
            entity.CreatedAt));
    }

    public async Task<OperationResult<bool>> DeleteKeywordAsync(
        Guid adminId,
        Guid keywordId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.BannedKeywords.FirstOrDefaultAsync(k => k.Id == keywordId, cancellationToken);
        if (entity is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.ModerationKeywordNotFound);
        }

        var removedKeyword = entity.Keyword;
        _db.BannedKeywords.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogWriter.WriteAsync(
            adminId,
            "Keyword.Delete",
            "BannedKeyword",
            keywordId,
            new { keyword = removedKeyword },
            ipAddress,
            cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    private async Task<Dictionary<DateOnly, DailyStat>> ComputeDailyStatsMapAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var startUtc = new DateTimeOffset(fromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var endUtc = new DateTimeOffset(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var userDates = await _db.Users.AsNoTracking()
            .Where(u => u.CreatedAt >= startUtc && u.CreatedAt < endUtc)
            .Select(u => u.CreatedAt)
            .ToListAsync(cancellationToken);

        var postRows = await _db.Posts.AsNoTracking()
            .Where(p => p.CreatedAt >= startUtc && p.CreatedAt < endUtc && p.DeletedAt == null)
            .Select(p => new { p.CreatedAt, p.AuthorId })
            .ToListAsync(cancellationToken);

        var commentRows = await _db.Comments.AsNoTracking()
            .Where(c => c.CreatedAt >= startUtc && c.CreatedAt < endUtc && c.DeletedAt == null)
            .Select(c => new { c.CreatedAt, c.AuthorId })
            .ToListAsync(cancellationToken);

        var messageRows = await _db.Messages.AsNoTracking()
            .Where(m => m.CreatedAt >= startUtc && m.CreatedAt < endUtc && m.DeletedAt == null)
            .Select(m => new { m.CreatedAt, m.SenderId })
            .ToListAsync(cancellationToken);

        var callDates = await _db.Calls.AsNoTracking()
            .Where(c => c.CreatedAt >= startUtc && c.CreatedAt < endUtc)
            .Select(c => c.CreatedAt)
            .ToListAsync(cancellationToken);

        var reportDates = await _db.Reports.AsNoTracking()
            .Where(r => r.CreatedAt >= startUtc && r.CreatedAt < endUtc)
            .Select(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        var activeByDate = new Dictionary<DateOnly, HashSet<Guid>>();
        var map = new Dictionary<DateOnly, DailyStat>();

        DailyStat GetOrCreate(DateOnly date)
        {
            if (!map.TryGetValue(date, out var stat))
            {
                stat = new DailyStat { StatDate = date };
                map[date] = stat;
            }
            return stat;
        }

        void MarkActive(DateOnly date, Guid userId)
        {
            if (!activeByDate.TryGetValue(date, out var set))
            {
                set = [];
                activeByDate[date] = set;
            }
            set.Add(userId);
        }

        foreach (var dt in userDates)
        {
            GetOrCreate(DateOnly.FromDateTime(dt.UtcDateTime)).NewUsers++;
        }

        foreach (var row in postRows)
        {
            var date = DateOnly.FromDateTime(row.CreatedAt.UtcDateTime);
            GetOrCreate(date).NewPosts++;
            MarkActive(date, row.AuthorId);
        }

        foreach (var row in commentRows)
        {
            var date = DateOnly.FromDateTime(row.CreatedAt.UtcDateTime);
            GetOrCreate(date).NewComments++;
            MarkActive(date, row.AuthorId);
        }

        foreach (var row in messageRows)
        {
            var date = DateOnly.FromDateTime(row.CreatedAt.UtcDateTime);
            GetOrCreate(date).NewMessages++;
            MarkActive(date, row.SenderId);
        }

        foreach (var dt in callDates)
        {
            GetOrCreate(DateOnly.FromDateTime(dt.UtcDateTime)).CallsCount++;
        }

        foreach (var dt in reportDates)
        {
            GetOrCreate(DateOnly.FromDateTime(dt.UtcDateTime)).ReportsCount++;
        }

        foreach (var (date, activeSet) in activeByDate)
        {
            GetOrCreate(date).ActiveUsers = activeSet.Count;
        }

        return map;
    }

    private sealed record TargetPreviewInfo(string? Content, string Status);

    private async Task<List<AdminReportItemDto>> MapReportDtosAsync(
        IReadOnlyList<Report> reports,
        CancellationToken cancellationToken)
    {
        var postIds = reports.Where(r => r.TargetType == ReportTargetType.Post).Select(r => r.TargetId).Distinct().ToList();
        var commentIds = reports.Where(r => r.TargetType == ReportTargetType.Comment).Select(r => r.TargetId).Distinct().ToList();
        var messageIds = reports.Where(r => r.TargetType == ReportTargetType.Message).Select(r => r.TargetId).Distinct().ToList();

        var postInfos = postIds.Count == 0
            ? new Dictionary<Guid, TargetPreviewInfo>()
            : await _db.Posts.AsNoTracking()
                .Where(p => postIds.Contains(p.Id))
                .Select(p => new { p.Id, p.Content, p.DeletedAt, p.Status })
                .ToDictionaryAsync(
                    x => x.Id,
                    x => new TargetPreviewInfo(TrimPreview(x.Content), x.DeletedAt != null ? "Deleted" : x.Status.ToString()),
                    cancellationToken);

        var commentInfos = commentIds.Count == 0
            ? new Dictionary<Guid, TargetPreviewInfo>()
            : await _db.Comments.AsNoTracking()
                .Where(c => commentIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Content, c.DeletedAt, c.Status })
                .ToDictionaryAsync(
                    x => x.Id,
                    x => new TargetPreviewInfo(TrimPreview(x.Content), x.DeletedAt != null ? "Deleted" : x.Status.ToString()),
                    cancellationToken);

        var messageInfos = messageIds.Count == 0
            ? new Dictionary<Guid, TargetPreviewInfo>()
            : await _db.Messages.AsNoTracking()
                .Where(m => messageIds.Contains(m.Id))
                .Select(m => new { m.Id, m.Content, m.DeletedAt, m.Type })
                .ToDictionaryAsync(
                    x => x.Id,
                    x => new TargetPreviewInfo(TrimPreview(x.Content), x.DeletedAt != null ? "Deleted" : x.Type.ToString()),
                    cancellationToken);

        return reports.Select(r =>
        {
            string? preview = null;
            string? targetStatus = null;

            switch (r.TargetType)
            {
                case ReportTargetType.Post when postInfos.TryGetValue(r.TargetId, out var p):
                    preview = p.Content;
                    targetStatus = p.Status;
                    break;
                case ReportTargetType.Comment when commentInfos.TryGetValue(r.TargetId, out var c):
                    preview = c.Content;
                    targetStatus = c.Status;
                    break;
                case ReportTargetType.Message when messageInfos.TryGetValue(r.TargetId, out var m):
                    preview = m.Content;
                    targetStatus = m.Status;
                    break;
                case ReportTargetType.User when r.TargetOwner is not null:
                    preview = r.TargetOwner.Profile?.DisplayName ?? r.TargetOwner.UserName;
                    targetStatus = r.TargetOwner.AccountStatus;
                    break;
            }

            return new AdminReportItemDto(
                r.Id,
                ToAuthor(r.Reporter),
                r.TargetType.ToString(),
                r.TargetId,
                r.TargetOwner is null ? null : ToAuthor(r.TargetOwner),
                preview,
                targetStatus,
                r.Reason.ToString(),
                r.Description,
                r.Status.ToString(),
                r.Handler is null ? null : ToAuthor(r.Handler),
                r.HandledAt,
                r.ResolutionNote,
                r.CreatedAt);
        }).ToList();
    }

    private async Task NotifyOwnerAsync(
        Guid recipientId,
        Guid adminId,
        string entityType,
        Guid entityId,
        string title,
        string body,
        CancellationToken cancellationToken)
    {
        if (_notificationService is null || recipientId == adminId)
        {
            return;
        }

        try
        {
            await _notificationService.CreateAndPushAsync(
                recipientId,
                actorId: adminId,
                NotificationType.AdminAction,
                entityType,
                entityId,
                title,
                body,
                data: null,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gửi được thông báo AdminAction tới {RecipientId}", recipientId);
        }
    }

    private static AdminAuthorDto ToAuthor(ApplicationUser user) =>
        new(
            user.Id,
            user.UserName ?? string.Empty,
            user.Profile?.DisplayName ?? string.Empty,
            user.AccountStatus);

    private static AdminPostItemDto ToPostDto(Post post, int reportCount) =>
        new(
            post.Id,
            ToAuthor(post.Author),
            post.Content,
            post.Visibility.ToString(),
            post.Status.ToString(),
            post.Media.Count,
            post.LikeCount,
            post.CommentCount,
            reportCount,
            post.CreatedAt,
            post.UpdatedAt);

    private static AdminCommentItemDto ToCommentDto(Comment comment, int reportCount) =>
        new(
            comment.Id,
            comment.PostId,
            comment.ParentCommentId,
            ToAuthor(comment.Author),
            comment.Content,
            comment.Status.ToString(),
            comment.ReplyCount,
            reportCount,
            comment.CreatedAt);

    private static string? NormalizeReason(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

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
