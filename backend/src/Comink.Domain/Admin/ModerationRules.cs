// Quy tắc nghiệp vụ kiểm duyệt nội dung, báo cáo vi phạm và từ khóa cấm (GĐ 7 — Ưu tiên 7).
using System.Globalization;
using System.Text;
using Comink.Domain.Enums;

namespace Comink.Domain.Admin;

/// <summary>Hằng số và hàm thuần xử lý quy tắc báo cáo vi phạm và khớp từ khóa kiểm duyệt.</summary>
public static class ModerationRules
{
    public const int MaxReportDescriptionLength = 1000;
    public const int MaxResolutionNoteLength = 1000;
    public const int MaxKeywordLength = 100;
    public const int MaxModerationReasonLength = 500;

    /// <summary>
    /// Báo cáo chỉ được chuyển trạng thái một lần từ <see cref="ReportStatus.Pending"/>
    /// sang <see cref="ReportStatus.Resolved"/> hoặc <see cref="ReportStatus.Dismissed"/>.
    /// </summary>
    public static bool CanHandleReport(ReportStatus current) => current == ReportStatus.Pending;

    /// <summary>
    /// Chuẩn hóa văn bản/từ khóa về chữ thường, bỏ dấu tiếng Việt (kể cả <c>đ</c>) và gom khoảng trắng.
    /// Giúp bộ lọc từ khóa bắt đúng cả khi người dùng gõ không dấu hoặc viết hoa lẫn lộn.
    /// </summary>
    public static string NormalizeKeyword(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var decomposed = raw.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;

        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
                continue;
            }

            var mapped = ch switch
            {
                'đ' or 'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            };

            sb.Append(mapped);
            lastWasSpace = false;
        }

        return sb.ToString().Trim();
    }

    /// <summary>
    /// Quét nội dung qua danh sách từ khóa đã chuẩn hóa; trả mức hành động cao nhất
    /// (<see cref="KeywordAction.Block"/> ưu tiên hơn <see cref="KeywordAction.Flag"/>)
    /// cùng danh sách các từ khóa khớp theo thứ tự xuất hiện trong cấu hình.
    /// </summary>
    public static (KeywordAction? HighestAction, IReadOnlyList<string> MatchedKeywords) EvaluateContent(
        string? content,
        IReadOnlyCollection<(string Keyword, KeywordAction Action)> keywords)
    {
        if (string.IsNullOrWhiteSpace(content) || keywords.Count == 0)
        {
            return (null, []);
        }

        var normalizedContent = NormalizeKeyword(content);
        if (string.IsNullOrEmpty(normalizedContent))
        {
            return (null, []);
        }

        KeywordAction? highest = null;
        var matched = new List<string>();

        foreach (var (rawKeyword, action) in keywords)
        {
            var keyword = NormalizeKeyword(rawKeyword);
            if (string.IsNullOrEmpty(keyword))
            {
                continue;
            }

            if (ContainsWholePhrase(normalizedContent, keyword))
            {
                matched.Add(keyword);
                if (highest is null || action == KeywordAction.Block)
                {
                    highest = action;
                }
            }
        }

        return (highest, matched);
    }

    /// <summary>
    /// Kiểm tra từ/cụm từ khớp theo ranh giới ký tự chữ-số để tránh bắt nhầm từ bình thường
    /// chứa từ khóa như một phần bên trong (ví dụ từ khóa ngắn nằm giữa một từ ghép).
    /// </summary>
    private static bool ContainsWholePhrase(string text, string keyword)
    {
        var searchIndex = 0;
        while (searchIndex <= text.Length - keyword.Length)
        {
            var foundAt = text.IndexOf(keyword, searchIndex, StringComparison.Ordinal);
            if (foundAt < 0)
            {
                return false;
            }

            var leftBoundary = foundAt == 0 || !char.IsLetterOrDigit(text[foundAt - 1]);
            var rightIndex = foundAt + keyword.Length;
            var rightBoundary = rightIndex == text.Length || !char.IsLetterOrDigit(text[rightIndex]);

            if (leftBoundary && rightBoundary)
            {
                return true;
            }

            searchIndex = foundAt + 1;
        }

        return false;
    }
}
