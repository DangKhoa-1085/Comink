// DTO cho Trợ lý AI Chatbot, hỗ trợ viết bài, tóm tắt hội thoại và hạn mức sử dụng.
namespace Comink.Application.Ai.Dtos;

/// <summary>Thông tin hạn mức gọi AI trong ngày (UTC) và trạng thái kết nối provider.</summary>
public record AiQuotaDto(
    bool IsAvailable,
    string Provider,
    string Model,
    int UsedToday,
    int DailyLimit,
    int RemainingToday);

/// <summary>Tóm tắt một phiên chat AI trong danh sách lịch sử của người dùng.</summary>
public record AiConversationSummaryDto(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Một tin nhắn trong phiên chatbot AI.</summary>
public record AiMessageDto(
    Guid Id,
    string Role,
    string Content,
    DateTimeOffset CreatedAt);

/// <summary>Dữ liệu tệp người dùng đính kèm cho AI phân tích trong lượt hỏi hiện tại.</summary>
public record AiAttachmentInput(
    string FileName,
    string ContentType,
    byte[] Data);

/// <summary>Yêu cầu gửi tin nhắn tới chatbot AI (tạo phiên mới nếu <c>ConversationId</c> null).</summary>
public record SendAiChatRequest(
    Guid? ConversationId,
    string Message,
    string? Language = null);

/// <summary>Phản hồi sau khi gửi tin nhắn tới chatbot AI.</summary>
public record SendAiChatResponse(
    AiConversationSummaryDto Conversation,
    AiMessageDto UserMessage,
    AiMessageDto AssistantMessage,
    AiQuotaDto Quota);

/// <summary>Yêu cầu trợ lý AI gợi ý viết bài đăng.</summary>
public record WritingAssistRequest(
    string Topic,
    string? Tone = null,
    string? Language = null);

/// <summary>Nội dung bài viết do AI gợi ý.</summary>
public record WritingAssistResponse(
    string SuggestedContent,
    AiQuotaDto Quota);

/// <summary>Yêu cầu tóm tắt các tin nhắn gần đây trong một hội thoại chat.</summary>
public record SummarizeConversationRequest(
    int? MessageCount = null,
    string? Language = null);

/// <summary>Kết quả tóm tắt cuộc trò chuyện (không lưu nội dung tin gốc vào bảng AI).</summary>
public record SummarizeConversationResponse(
    Guid ConversationId,
    int SummarizedMessageCount,
    string Summary,
    AiQuotaDto Quota);
