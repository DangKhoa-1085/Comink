// Quy tắc nghiệp vụ và giới hạn cho tính năng AI (GĐ 7 — Ưu tiên 8).
namespace Comink.Domain.Ai;

/// <summary>Hằng số giới hạn và hàm thuần xử lý tiêu đề/hạn mức AI.</summary>
public static class AiRules
{
    public const int MaxPromptLength = 2000;
    public const int MaxConversationTitleLength = 100;
    public const int MaxContextMessages = 20;
    public const int MinSummarizeMessages = 5;
    public const int DefaultSummarizeMessages = 30;
    public const int MaxSummarizeMessages = 40;
    public const int DefaultDailyQuota = 30;
    public const long MaxAttachmentBytes = 10L * 1024 * 1024;
    public const int MaxExtractedTextLength = 30_000;

    /// <summary>Rút gọn tin nhắn đầu tiên thành tiêu đề ngắn gọn (tối đa 80 ký tự) cho phiên chat AI.</summary>
    public static string DeriveTitle(string? firstMessage)
    {
        if (string.IsNullOrWhiteSpace(firstMessage))
        {
            return "Trò chuyện AI mới";
        }

        var singleLine = string.Join(
            ' ',
            firstMessage
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (singleLine.Length <= 80)
        {
            return singleLine;
        }

        return $"{singleLine[..77]}...";
    }

    /// <summary>Kiểm tra người dùng còn lượt gọi AI trong ngày hay không.</summary>
    public static bool HasQuotaRemaining(int usedToday, int dailyLimit) =>
        dailyLimit > 0 && usedToday < dailyLimit;
}
