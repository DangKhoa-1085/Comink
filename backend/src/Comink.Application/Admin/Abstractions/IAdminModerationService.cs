// Giao diện quản trị & kiểm duyệt nâng cao (Dashboard, Nội dung, Báo cáo, Nhật ký, Từ khóa).
using Comink.Application.Admin.Dtos;
using Comink.Application.Common;
using Comink.Domain.Enums;

namespace Comink.Application.Admin.Abstractions;

/// <summary>Các nghiệp vụ quản trị và kiểm duyệt nâng cao chỉ dành cho role <c>Admin</c>.</summary>
public interface IAdminModerationService
{
    Task<OperationResult<AdminDashboardDto>> GetDashboardAsync(
        int days = 14,
        CancellationToken cancellationToken = default);

    Task<OperationResult<int>> RebuildDailyStatsAsync(
        int days = 30,
        CancellationToken cancellationToken = default);

    Task<OperationResult<PagedList<AdminPostItemDto>>> ListPostsAsync(
        string? search,
        ContentStatus? status,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminPostItemDto>> HidePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminPostItemDto>> RestorePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<bool>> DeletePostAsync(
        Guid adminId,
        Guid postId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<PagedList<AdminCommentItemDto>>> ListCommentsAsync(
        string? search,
        ContentStatus? status,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminCommentItemDto>> HideCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminCommentItemDto>> RestoreCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<bool>> DeleteCommentAsync(
        Guid adminId,
        Guid commentId,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<PagedList<AdminReportItemDto>>> ListReportsAsync(
        ReportStatus? status,
        ReportTargetType? targetType,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminReportItemDto>> HandleReportAsync(
        Guid adminId,
        Guid reportId,
        HandleReportRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<PagedList<AdminAuditLogDto>>> ListAuditLogsAsync(
        string? actionFilter,
        Guid? adminId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<BannedKeywordDto>>> ListKeywordsAsync(
        string? search,
        CancellationToken cancellationToken = default);

    Task<OperationResult<BannedKeywordDto>> CreateKeywordAsync(
        Guid adminId,
        CreateBannedKeywordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<OperationResult<bool>> DeleteKeywordAsync(
        Guid adminId,
        Guid keywordId,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
