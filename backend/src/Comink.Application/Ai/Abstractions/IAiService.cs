// Giao diện nghiệp vụ AI: Chatbot đa phiên, Hỗ trợ viết bài, Tóm tắt tin nhắn.
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;

namespace Comink.Application.Ai.Abstractions;

/// <summary>Dịch vụ AI có kiểm soát hạn mức ngày và quyền truy cập dữ liệu.</summary>
public interface IAiService
{
    Task<OperationResult<AiQuotaDto>> GetQuotaAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AiConversationSummaryDto>>> ListConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AiMessageDto>>> GetMessagesAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<bool>> DeleteConversationAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<SendAiChatResponse>> SendChatMessageAsync(
        Guid userId,
        SendAiChatRequest request,
        CancellationToken cancellationToken = default) =>
        SendChatMessageAsync(userId, request, null, cancellationToken);

    Task<OperationResult<SendAiChatResponse>> SendChatMessageAsync(
        Guid userId,
        SendAiChatRequest request,
        AiAttachmentInput? attachment,
        CancellationToken cancellationToken = default);

    Task<OperationResult<WritingAssistResponse>> WritingAssistAsync(
        Guid userId,
        WritingAssistRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<SummarizeConversationResponse>> SummarizeConversationAsync(
        Guid userId,
        Guid conversationId,
        SummarizeConversationRequest request,
        CancellationToken cancellationToken = default);
}
