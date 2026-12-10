// DTO cho Dashboard, quản lý bài viết/bình luận, báo cáo vi phạm, nhật ký và từ khóa kiểm duyệt.
using System.Text.Json.Serialization;
using Comink.Domain.Enums;

namespace Comink.Application.Admin.Dtos;

/// <summary>Số liệu tổng quan trên Dashboard quản trị.</summary>
public record AdminOverviewStats(
    int TotalUsers,
    int ActiveUsers,
    int LockedUsers,
    int TotalPosts,
    int HiddenPosts,
    int TotalComments,
    int HiddenComments,
    int PendingReports,
    int TotalMessages,
    int TotalCalls,
    int ActiveKeywords);

/// <summary>Một dòng thống kê theo ngày (<c>daily_stats</c>).</summary>
public record DailyStatDto(
    DateOnly StatDate,
    int NewUsers,
    int ActiveUsers,
    int NewPosts,
    int NewComments,
    int NewMessages,
    int CallsCount,
    int ReportsCount);

/// <summary>Dữ liệu đầy đủ của màn hình Dashboard quản trị.</summary>
public record AdminDashboardDto(
    AdminOverviewStats Overview,
    IReadOnlyList<DailyStatDto> DailyStats);

/// <summary>Tóm tắt tác giả hiển thị trong các danh sách quản trị.</summary>
public record AdminAuthorDto(
    Guid Id,
    string UserName,
    string DisplayName,
    string AccountStatus);

/// <summary>Bài viết hiển thị cho quản trị viên (gồm cả bài đang ẩn).</summary>
public record AdminPostItemDto(
    Guid Id,
    AdminAuthorDto Author,
    string? Content,
    string Visibility,
    string Status,
    int MediaCount,
    int LikeCount,
    int CommentCount,
    int ReportCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>Bình luận hiển thị cho quản trị viên.</summary>
public record AdminCommentItemDto(
    Guid Id,
    Guid PostId,
    Guid? ParentCommentId,
    AdminAuthorDto Author,
    string Content,
    string Status,
    int ReplyCount,
    int ReportCount,
    DateTimeOffset CreatedAt);

/// <summary>Yêu cầu ẩn / khôi phục / xóa nội dung kèm lý do ghi vào nhật ký.</summary>
public record ModerationActionRequest(string? Reason);

/// <summary>Yêu cầu người dùng gửi báo cáo vi phạm.</summary>
public record CreateReportRequest(
    ReportTargetType TargetType,
    Guid TargetId,
    ReportReason Reason,
    string? Description);

/// <summary>Bản ghi báo cáo vi phạm trả về sau khi tạo hoặc trong hàng đợi admin.</summary>
public record AdminReportItemDto(
    Guid Id,
    AdminAuthorDto Reporter,
    string TargetType,
    Guid TargetId,
    AdminAuthorDto? TargetOwner,
    string? TargetPreview,
    string? TargetStatus,
    string Reason,
    string? Description,
    string Status,
    AdminAuthorDto? Handler,
    DateTimeOffset? HandledAt,
    string? ResolutionNote,
    DateTimeOffset CreatedAt);

/// <summary>Hành động xử lý báo cáo do admin chọn.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReportResolutionDecision
{
    Resolve,
    Dismiss
}

/// <summary>Tác động lên đối tượng bị báo cáo khi admin bấm xử lý.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReportContentAction
{
    None,
    HideContent,
    DeleteContent,
    LockUser
}

/// <summary>Yêu cầu xử lý một báo cáo vi phạm.</summary>
public record HandleReportRequest(
    ReportResolutionDecision Decision,
    ReportContentAction ContentAction,
    string? Note);

/// <summary>Một dòng nhật ký quản trị (<c>audit_logs</c>).</summary>
public record AdminAuditLogDto(
    Guid Id,
    AdminAuthorDto Admin,
    string Action,
    string? TargetType,
    Guid? TargetId,
    string? Details,
    string? IpAddress,
    DateTimeOffset CreatedAt);

/// <summary>Từ khóa kiểm duyệt (<c>banned_keywords</c>).</summary>
public record BannedKeywordDto(
    Guid Id,
    string Keyword,
    string Action,
    AdminAuthorDto? Creator,
    DateTimeOffset CreatedAt);

/// <summary>Yêu cầu thêm từ khóa kiểm duyệt mới.</summary>
public record CreateBannedKeywordRequest(
    string Keyword,
    KeywordAction Action);
