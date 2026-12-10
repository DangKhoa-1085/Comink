// Giao diện kiểm duyệt nội dung bằng danh sách từ khóa cấm (Flag / Block).
using Comink.Domain.Enums;

namespace Comink.Application.Admin.Abstractions;

/// <summary>Kết quả kiểm tra một đoạn văn bản qua bộ từ khóa kiểm duyệt.</summary>
public record ContentModerationEvaluation(
    KeywordAction? Action,
    IReadOnlyList<string> MatchedKeywords)
{
    public bool IsBlocked => Action == KeywordAction.Block;
    public bool IsFlagged => Action == KeywordAction.Flag;
}

/// <summary>Quét từ khóa cấm và tự động gắn cờ báo cáo khi cần.</summary>
public interface IContentModerationService
{
    Task<ContentModerationEvaluation> EvaluateAsync(
        string? content,
        CancellationToken cancellationToken = default);

    Task CreateAutoFlagReportAsync(
        ReportTargetType targetType,
        Guid targetId,
        Guid targetOwnerId,
        IReadOnlyList<string> matchedKeywords,
        CancellationToken cancellationToken = default);
}
