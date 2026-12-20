// DTO cho bài viết, media và bình luận (docs/05_api_contract.md mục 7.4–7.6).
namespace Comink.Application.Social.Dtos;

/// <summary>Ảnh hoặc video đính kèm của bài viết.</summary>
public record MediaDto(
    Guid Id,
    string Url,
    string? ThumbnailUrl,
    int? Width,
    int? Height,
    string ResourceType = "Image",
    string? MimeType = null,
    string? OriginalFilename = null,
    long SizeBytes = 0,
    decimal? DurationSeconds = null);

/// <summary>Tổng số lượt theo từng loại cảm xúc của bài viết.</summary>
public record PostReactionCountDto(string Type, int Count);

/// <summary>Một người đã thả cảm xúc trên bài viết kèm trạng thái quan hệ với người xem.</summary>
public record PostReactionItemDto(
    UserSummaryDto User,
    string ReactionType,
    DateTimeOffset CreatedAt);

/// <summary>Phản hồi danh sách người thả cảm xúc bài viết (kèm tổng hợp từng tab).</summary>
public record PostReactionsResponse(
    int TotalCount,
    IReadOnlyList<PostReactionCountDto> Counts,
    IReadOnlyList<PostReactionItemDto> Items,
    string? NextCursor,
    bool HasMore);

/// <summary>Yêu cầu thả hoặc đổi cảm xúc bài viết.</summary>
public record ReactPostRequest(string? ReactionType);

/// <summary>Bài viết trả về cho client.</summary>
public record PostDto(
    Guid Id,
    UserSummaryDto Author,
    string? Content,
    string Visibility,
    IReadOnlyList<MediaDto> Media,
    PostDto? SharedPost,
    int LikeCount,
    int CommentCount,
    int ShareCount,
    bool LikedByMe,
    bool IsMine,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    string? MyReaction = null,
    IReadOnlyList<PostReactionCountDto>? ReactionSummary = null);

/// <summary>Bình luận của bài viết.</summary>
public record CommentDto(
    Guid Id,
    Guid PostId,
    Guid? ParentCommentId,
    UserSummaryDto Author,
    string Content,
    int ReplyCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>Yêu cầu tạo bài viết.</summary>
public record CreatePostRequest(
    string? Content,
    string? Visibility,
    IReadOnlyList<Guid>? MediaIds,
    Guid? SharedPostId);

/// <summary>Yêu cầu sửa bài viết; trường bỏ trống thì giữ nguyên.</summary>
public record UpdatePostRequest(string? Content, string? Visibility);

/// <summary>Yêu cầu tạo bình luận / trả lời.</summary>
public record CreateCommentRequest(string Content, Guid? ParentCommentId);

/// <summary>Yêu cầu sửa bình luận.</summary>
public record UpdateCommentRequest(string Content);

/// <summary>Giới hạn nghiệp vụ của nhóm bài viết.</summary>
public static class PostLimits
{
    /// <summary>Độ dài tối đa của nội dung bài viết.</summary>
    public const int MaxContentLength = 5000;

    /// <summary>Số ảnh tối đa cho một bài.</summary>
    public const int MaxMediaPerPost = 10;

    /// <summary>Tên phạm vi hiển thị hợp lệ.</summary>
    public static readonly string[] VisibilityValues = ["Public", "Friends", "OnlyMe"];
}
