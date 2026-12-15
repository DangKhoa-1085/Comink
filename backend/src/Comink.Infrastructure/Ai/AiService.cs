// Nghiệp vụ AI Chatbox, Gợi ý viết bài và Tóm tắt hội thoại với hạn mức mỗi ngày theo người dùng.
using System.Text;
using Comink.Application.Ai.Abstractions;
using Comink.Application.Ai.Dtos;
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Domain.Ai;
using Comink.Domain.Enums;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Comink.Infrastructure.Ai;

/// <summary>Điều phối nghiệp vụ AI qua <see cref="IAiProvider"/> và lưu lịch sử/usage vào CSDL.</summary>
public class AiService : IAiService
{
    private readonly ApplicationDbContext _db;
    private readonly IAiProvider _aiProvider;
    private readonly AiProviderOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AiService> _logger;

    public AiService(
        ApplicationDbContext db,
        IAiProvider aiProvider,
        IOptions<AiProviderOptions> options,
        TimeProvider timeProvider,
        ILogger<AiService> logger)
    {
        _db = db;
        _aiProvider = aiProvider;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<OperationResult<AiQuotaDto>> GetQuotaAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var quota = await BuildQuotaDtoAsync(userId, cancellationToken);
        return OperationResult<AiQuotaDto>.Success(quota);
    }

    public async Task<OperationResult<IReadOnlyList<AiConversationSummaryDto>>> ListConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var items = await _db.AiConversations
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(50)
            .Select(c => new AiConversationSummaryDto(c.Id, c.Title, c.CreatedAt, c.UpdatedAt))
            .ToListAsync(cancellationToken);

        return OperationResult<IReadOnlyList<AiConversationSummaryDto>>.Success(items);
    }

    public async Task<OperationResult<IReadOnlyList<AiMessageDto>>> GetMessagesAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var ownsConversation = await _db.AiConversations
            .AsNoTracking()
            .AnyAsync(c => c.Id == conversationId && c.UserId == userId, cancellationToken);

        if (!ownsConversation)
        {
            return OperationResult<IReadOnlyList<AiMessageDto>>.Failure(ErrorCodes.AiConversationNotFound);
        }

        var messages = await _db.AiMessages
            .AsNoTracking()
            .Where(m => m.AiConversationId == conversationId)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(m => new AiMessageDto(m.Id, m.Role.ToString(), m.Content, m.CreatedAt))
            .ToListAsync(cancellationToken);

        return OperationResult<IReadOnlyList<AiMessageDto>>.Success(messages);
    }

    public async Task<OperationResult<bool>> DeleteConversationAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.AiConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId, cancellationToken);

        if (conversation is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.AiConversationNotFound);
        }

        _db.AiConversations.Remove(conversation);
        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    public Task<OperationResult<SendAiChatResponse>> SendChatMessageAsync(
        Guid userId,
        SendAiChatRequest request,
        CancellationToken cancellationToken = default) =>
        SendChatMessageAsync(userId, request, null, cancellationToken);

    public async Task<OperationResult<SendAiChatResponse>> SendChatMessageAsync(
        Guid userId,
        SendAiChatRequest request,
        AiAttachmentInput? attachment,
        CancellationToken cancellationToken = default)
    {
        ProcessedAiAttachment? processedAttachment = null;
        if (attachment is not null)
        {
            var attachmentResult = AiAttachmentProcessor.Process(attachment);
            if (!attachmentResult.Succeeded)
            {
                return OperationResult<SendAiChatResponse>.Failure(attachmentResult.ErrorCode!);
            }

            processedAttachment = attachmentResult.Value;
        }

        var userText = request.Message?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(userText) && processedAttachment is null)
        {
            return OperationResult<SendAiChatResponse>.Failure(ErrorCodes.ValidationFailed);
        }

        var gateError = await EnsureAvailableAndWithinQuotaAsync(userId, AiFeature.Chatbot, cancellationToken);
        if (gateError is not null)
        {
            return OperationResult<SendAiChatResponse>.Failure(gateError);
        }

        AiConversation? conversation = null;
        List<AiMessage> history = [];

        if (request.ConversationId.HasValue)
        {
            conversation = await _db.AiConversations.FirstOrDefaultAsync(
                c => c.Id == request.ConversationId.Value && c.UserId == userId,
                cancellationToken);

            if (conversation is null)
            {
                return OperationResult<SendAiChatResponse>.Failure(ErrorCodes.AiConversationNotFound);
            }

            history = await _db.AiMessages
                .AsNoTracking()
                .Where(m => m.AiConversationId == conversation.Id)
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .Take(AiRules.MaxContextMessages)
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .ToListAsync(cancellationToken);
        }

        var isVi = IsVietnamese(request.Language);
        var promptForModel = string.IsNullOrEmpty(userText)
            ? (isVi
                ? "Hãy đọc, tóm tắt và phân tích nội dung tệp đính kèm này."
                : "Please read, summarize, and analyze the attached file.")
            : userText;

        if (processedAttachment?.ExtractedText is { Length: > 0 } extractedText)
        {
            promptForModel = $"{promptForModel}\n\n[Nội dung tệp: {processedAttachment.SafeFileName}]\n```\n{extractedText}\n```";
        }

        IReadOnlyList<AiInlineAttachment>? inlineAttachments = processedAttachment?.InlineAttachment is not null
            ? [processedAttachment.InlineAttachment]
            : null;

        var storedUserContent = processedAttachment is null
            ? userText
            : string.IsNullOrEmpty(userText)
                ? $"[📎 {processedAttachment.SafeFileName}]"
                : $"[📎 {processedAttachment.SafeFileName}]\n{userText}";

        var systemInstruction = isVi
            ? "Bạn là Trợ lý Comink AI, hỗ trợ sinh viên và thành viên cộng đồng Comink học tập, viết nội dung, phân tích tệp dữ liệu và giải đáp thắc mắc một cách thân thiện, súc tích, rõ ràng bằng tiếng Việt (hoặc theo ngôn ngữ người dùng hỏi)."
            : "You are Comink AI Assistant, helping students and small communities study, draft posts, analyze attached files, and answer questions concisely and clearly.";

        var chatContext = new List<AiChatMessage>
        {
            new(AiRole.System, systemInstruction)
        };
        foreach (var item in history)
        {
            chatContext.Add(new AiChatMessage(
                item.Role == AiMessageRole.Assistant ? AiRole.Assistant : AiRole.User,
                item.Content));
        }
        chatContext.Add(new AiChatMessage(AiRole.User, promptForModel, inlineAttachments));

        var callResult = await InvokeProviderSafelyAsync(
            userId,
            AiFeature.Chatbot,
            chatContext,
            new AiOptions(MaxTokens: 2048, Temperature: 0.7f),
            cancellationToken);

        if (!callResult.Succeeded)
        {
            return OperationResult<SendAiChatResponse>.Failure(callResult.ErrorCode!);
        }

        var now = _timeProvider.GetUtcNow();
        if (conversation is null)
        {
            conversation = new AiConversation
            {
                UserId = userId,
                Title = AiRules.DeriveTitle(string.IsNullOrEmpty(userText) ? processedAttachment?.SafeFileName : userText),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.AiConversations.Add(conversation);
        }
        else
        {
            conversation.UpdatedAt = now;
        }

        var userMsg = new AiMessage
        {
            AiConversationId = conversation.Id,
            Role = AiMessageRole.User,
            Content = storedUserContent,
            CreatedAt = now
        };
        var assistantMsg = new AiMessage
        {
            AiConversationId = conversation.Id,
            Role = AiMessageRole.Assistant,
            Content = callResult.Value!.Content,
            CreatedAt = now.AddMilliseconds(1)
        };

        _db.AiMessages.AddRange(userMsg, assistantMsg);
        await _db.SaveChangesAsync(cancellationToken);

        var quota = await BuildQuotaDtoAsync(userId, cancellationToken);
        return OperationResult<SendAiChatResponse>.Success(new SendAiChatResponse(
            new AiConversationSummaryDto(conversation.Id, conversation.Title, conversation.CreatedAt, conversation.UpdatedAt),
            new AiMessageDto(userMsg.Id, userMsg.Role.ToString(), userMsg.Content, userMsg.CreatedAt),
            new AiMessageDto(assistantMsg.Id, assistantMsg.Role.ToString(), assistantMsg.Content, assistantMsg.CreatedAt),
            quota));
    }

    public async Task<OperationResult<WritingAssistResponse>> WritingAssistAsync(
        Guid userId,
        WritingAssistRequest request,
        CancellationToken cancellationToken = default)
    {
        var gateError = await EnsureAvailableAndWithinQuotaAsync(userId, AiFeature.WritingAssist, cancellationToken);
        if (gateError is not null)
        {
            return OperationResult<WritingAssistResponse>.Failure(gateError);
        }

        var isVi = IsVietnamese(request.Language);
        var tone = string.IsNullOrWhiteSpace(request.Tone) ? "Friendly" : request.Tone.Trim();
        var toneDescription = (isVi, tone.ToLowerInvariant()) switch
        {
            (true, "professional") => "lịch sự, chuyên nghiệp, mạch lạc",
            (true, "funny") => "vui vẻ, hài hước, trẻ trung cho sinh viên",
            (true, "concise") => "ngắn gọn, súc tích trong 2–3 câu",
            (true, _) => "thân thiện, gần gũi và tự nhiên",
            (false, "professional") => "professional, structured, and clear",
            (false, "funny") => "playful, witty, and relatable for students",
            (false, "concise") => "concise and punchy in 2–3 sentences",
            _ => "friendly, warm, and engaging"
        };

        var systemPrompt = isVi
            ? $"Bạn là trợ lý viết bài mạng xã hội cho sinh viên Comink. Hãy viết MỘT bài đăng hoàn chỉnh với giọng điệu {toneDescription}. Trả về trực tiếp nội dung bài đăng (có thể kèm 1-2 emoji phù hợp), không thêm lời mở đầu giải thích."
            : $"You are a social post assistant for Comink students. Write ONE ready-to-publish post in a {toneDescription} tone. Return only the post content without meta commentary.";

        var callResult = await InvokeProviderSafelyAsync(
            userId,
            AiFeature.WritingAssist,
            [new AiChatMessage(AiRole.System, systemPrompt), new AiChatMessage(AiRole.User, request.Topic.Trim())],
            new AiOptions(MaxTokens: 500, Temperature: 0.8f),
            cancellationToken);

        if (!callResult.Succeeded)
        {
            return OperationResult<WritingAssistResponse>.Failure(callResult.ErrorCode!);
        }

        var quota = await BuildQuotaDtoAsync(userId, cancellationToken);
        return OperationResult<WritingAssistResponse>.Success(new WritingAssistResponse(callResult.Value!.Content, quota));
    }

    public async Task<OperationResult<SummarizeConversationResponse>> SummarizeConversationAsync(
        Guid userId,
        Guid conversationId,
        SummarizeConversationRequest request,
        CancellationToken cancellationToken = default)
    {
        // Bảo mật bắt buộc (AGENTS.md mục 8.5): chỉ thành viên còn trong hội thoại mới được tóm tắt.
        var member = await _db.ConversationMembers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                m => m.ConversationId == conversationId && m.UserId == userId && m.LeftAt == null,
                cancellationToken);

        if (member is null)
        {
            return OperationResult<SummarizeConversationResponse>.Failure(ErrorCodes.ConversationNotFound);
        }

        var takeCount = Math.Clamp(
            request.MessageCount ?? AiRules.DefaultSummarizeMessages,
            AiRules.MinSummarizeMessages,
            AiRules.MaxSummarizeMessages);

        var messagesQuery = _db.Messages
            .AsNoTracking()
            .Include(m => m.Sender).ThenInclude(s => s.Profile)
            .Where(m => m.ConversationId == conversationId &&
                        m.DeletedAt == null &&
                        !m.IsEncrypted &&
                        m.Type == MessageType.Text &&
                        !string.IsNullOrWhiteSpace(m.Content));

        if (member.ClearedAt.HasValue)
        {
            var clearedAt = member.ClearedAt.Value;
            messagesQuery = messagesQuery.Where(m => m.CreatedAt > clearedAt);
        }

        var recentMessages = await messagesQuery
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(takeCount)
            .ToListAsync(cancellationToken);

        if (recentMessages.Count == 0)
        {
            return OperationResult<SummarizeConversationResponse>.Failure(ErrorCodes.AiNoMessagesToSummarize);
        }

        var gateError = await EnsureAvailableAndWithinQuotaAsync(userId, AiFeature.Summarize, cancellationToken);
        if (gateError is not null)
        {
            return OperationResult<SummarizeConversationResponse>.Failure(gateError);
        }

        recentMessages.Reverse();
        var transcript = new StringBuilder();
        foreach (var msg in recentMessages)
        {
            var senderName = msg.Sender.Profile?.DisplayName ?? msg.Sender.UserName ?? "Thành viên";
            transcript.Append(senderName).Append(": ").AppendLine(msg.Content!.Trim());
        }

        var isVi = IsVietnamese(request.Language);
        var systemPrompt = isVi
            ? "Bạn là trợ lý tóm tắt hội thoại của Comink. Hãy tóm tắt đoạn trao đổi dưới đây thành các ý chính ngắn gọn bằng gạch đầu dòng tiếng Việt (nêu rõ quyết định, mốc thời gian hoặc việc cần làm nếu có). Không bịa thêm thông tin."
            : "You are Comink's conversation summarizer. Summarize the chat transcript below into clear bullet points highlighting key decisions, schedules, and action items. Do not invent facts.";

        var callResult = await InvokeProviderSafelyAsync(
            userId,
            AiFeature.Summarize,
            [new AiChatMessage(AiRole.System, systemPrompt), new AiChatMessage(AiRole.User, transcript.ToString())],
            new AiOptions(MaxTokens: 700, Temperature: 0.3f),
            cancellationToken);

        if (!callResult.Succeeded)
        {
            return OperationResult<SummarizeConversationResponse>.Failure(callResult.ErrorCode!);
        }

        var quota = await BuildQuotaDtoAsync(userId, cancellationToken);
        return OperationResult<SummarizeConversationResponse>.Success(
            new SummarizeConversationResponse(conversationId, recentMessages.Count, callResult.Value!.Content, quota));
    }

    private async Task<string?> EnsureAvailableAndWithinQuotaAsync(
        Guid userId,
        AiFeature feature,
        CancellationToken cancellationToken)
    {
        if (!_aiProvider.IsConfigured)
        {
            return ErrorCodes.AiProviderUnavailable;
        }

        var dailyLimit = Math.Max(0, _options.DailyQuotaPerUser);
        var usedToday = await CountSuccessfulCallsTodayAsync(userId, cancellationToken);
        if (!AiRules.HasQuotaRemaining(usedToday, dailyLimit))
        {
            _db.AiUsageLogs.Add(new AiUsageLog
            {
                UserId = userId,
                Feature = feature,
                Provider = _aiProvider.ProviderName,
                Model = _aiProvider.ModelName,
                Status = AiUsageStatus.RateLimited,
                CreatedAt = _timeProvider.GetUtcNow()
            });
            await _db.SaveChangesAsync(cancellationToken);
            return ErrorCodes.AiDailyQuotaExceeded;
        }

        return null;
    }

    private async Task<OperationResult<AiChatResult>> InvokeProviderSafelyAsync(
        Guid userId,
        AiFeature feature,
        IReadOnlyList<AiChatMessage> messages,
        AiOptions aiOptions,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _aiProvider.ChatWithUsageAsync(messages, aiOptions, cancellationToken);

            _db.AiUsageLogs.Add(new AiUsageLog
            {
                UserId = userId,
                Feature = feature,
                Provider = _aiProvider.ProviderName,
                Model = _aiProvider.ModelName,
                InputTokens = result.InputTokens,
                OutputTokens = result.OutputTokens,
                Status = AiUsageStatus.Success,
                CreatedAt = _timeProvider.GetUtcNow()
            });
            await _db.SaveChangesAsync(cancellationToken);

            return OperationResult<AiChatResult>.Success(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gọi nhà cung cấp AI {Provider} cho tính năng {Feature}", _aiProvider.ProviderName, feature);

            _db.AiUsageLogs.Add(new AiUsageLog
            {
                UserId = userId,
                Feature = feature,
                Provider = _aiProvider.ProviderName,
                Model = _aiProvider.ModelName,
                Status = AiUsageStatus.Failed,
                CreatedAt = _timeProvider.GetUtcNow()
            });
            await _db.SaveChangesAsync(cancellationToken);

            return OperationResult<AiChatResult>.Failure(ErrorCodes.AiProviderUnavailable);
        }
    }

    private async Task<AiQuotaDto> BuildQuotaDtoAsync(Guid userId, CancellationToken cancellationToken)
    {
        var dailyLimit = Math.Max(0, _options.DailyQuotaPerUser);
        var usedToday = await CountSuccessfulCallsTodayAsync(userId, cancellationToken);
        var remaining = Math.Max(0, dailyLimit - usedToday);

        return new AiQuotaDto(
            _aiProvider.IsConfigured,
            _aiProvider.ProviderName,
            _aiProvider.ModelName,
            usedToday,
            dailyLimit,
            remaining);
    }

    private Task<int> CountSuccessfulCallsTodayAsync(Guid userId, CancellationToken cancellationToken)
    {
        var todayUtc = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var startUtc = new DateTimeOffset(todayUtc.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        return _db.AiUsageLogs.CountAsync(
            l => l.UserId == userId &&
                 l.Status == AiUsageStatus.Success &&
                 l.CreatedAt >= startUtc,
            cancellationToken);
    }

    private static bool IsVietnamese(string? language) =>
        string.IsNullOrWhiteSpace(language) ||
        string.Equals(language.Trim(), "vi", StringComparison.OrdinalIgnoreCase);
}
