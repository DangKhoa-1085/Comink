// Nghiệp vụ tin nhắn: gửi (idempotent), đọc lịch sử theo con trỏ, phản hồi, chỉnh sửa,
// thu hồi và thả cảm xúc (docs/05_api_contract.md mục 8.5–8.6, 8.12–8.15).
using Comink.Application.Common;
using Comink.Application.Common.Interfaces;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using Comink.Application.Notifications.Abstractions;
using Comink.Domain.Enums;
using Comink.Domain.Messaging;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Comink.Infrastructure.Messaging;

/// <summary>Gửi và thao tác trên tin nhắn trong một hội thoại.</summary>
public class MessageService : IMessageService
{
    private readonly ApplicationDbContext _db;
    private readonly IChatNotifier _notifier;
    private readonly INotificationService? _notifications;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ILogger<MessageService>? _logger;
    private readonly ISpamProtectionService? _spamProtection;

    public MessageService(
        ApplicationDbContext db,
        IChatNotifier notifier,
        INotificationService? notifications = null,
        IServiceScopeFactory? scopeFactory = null,
        ILogger<MessageService>? logger = null,
        ISpamProtectionService? spamProtection = null)
    {
        _db = db;
        _notifier = notifier;
        _notifications = notifications;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _spamProtection = spamProtection;
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageSendResult>> SendAsync(
        Guid currentUserId,
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        // 1) Một truy vấn duy nhất lấy toàn bộ thành viên còn hiệu lực (dùng để kiểm tra quyền,
        //    tên người gửi, phát SignalR và lọc người tắt thông báo khi đẩy FCM).
        var members = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.LeftAt == null)
            .Select(m => new
            {
                m.UserId,
                m.MutedUntil,
                m.IsHidden,
                m.IsMarkedUnread,
                DisplayName = m.UserId == currentUserId
                    ? (m.User.Profile != null ? m.User.Profile.DisplayName : m.User.UserName)
                    : null
            })
            .ToListAsync(cancellationToken);

        var currentMember = members.FirstOrDefault(m => m.UserId == currentUserId);
        if (currentMember is null)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (await SocialLookup.IsDirectConversationBlockedAsync(_db, conversationId, cancellationToken))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessagingUserBlocked);
        }

        var mediaIds = request.MediaIds?.Distinct().ToList() ?? [];

        // 2) Kiểm tra dữ liệu đầu vào trong bộ nhớ trước khi chạm thêm vào DB.
        if (!MessageRules.HasPayload(request.Content, mediaIds.Count))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageContentRequired);
        }

        if (mediaIds.Count > MessageRules.MaxAttachments)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageTooManyAttachments);
        }

        if (!MessageRules.IsContentLengthValid(request.Content, request.IsEncrypted))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.ValidationFailed);
        }

        if (!request.IsEncrypted &&
            !string.IsNullOrWhiteSpace(request.Content) &&
            _spamProtection is not null &&
            await _spamProtection.IsDuplicateSpamAsync(currentUserId, "msg", request.Content, cancellationToken))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.SpamDetected);
        }

        // 3) Tin được phản hồi phải thuộc ĐÚNG hội thoại này và còn hiệu lực (nạp sẵn Sender/Profile để dựng DTO).
        MessageQuoteDto? replyToDto = null;
        if (request.ReplyToMessageId is not null)
        {
            var replyTarget = await _db.Messages
                .AsNoTracking()
                .Include(m => m.Sender)
                .ThenInclude(u => u.Profile)
                .FirstOrDefaultAsync(m => m.Id == request.ReplyToMessageId.Value, cancellationToken);

            if (replyTarget is null || replyTarget.ConversationId != conversationId)
            {
                return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageNotFound);
            }

            if (replyTarget.DeletedAt is not null)
            {
                return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageAlreadyDeleted);
            }

            replyToDto = MessagingMapping.ToQuoteDto(replyTarget);
        }

        // 4) Ảnh phải do chính người gửi tải lên với context = Message (giữ metadata để dựng DTO ngay).
        var assetById = new Dictionary<Guid, MediaAsset>();
        if (mediaIds.Count > 0)
        {
            var ownedAssets = await _db.MediaAssets
                .AsNoTracking()
                .Where(m => mediaIds.Contains(m.Id) &&
                            m.OwnerId == currentUserId &&
                            m.Context == MediaContext.Message &&
                            m.DeletedAt == null)
                .ToListAsync(cancellationToken);

            if (ownedAssets.Count != mediaIds.Count)
            {
                return OperationResult<MessageSendResult>.Failure(ErrorCodes.MediaNotOwned);
            }

            assetById = ownedAssets.ToDictionary(asset => asset.Id);
        }

        var attachmentTypes = mediaIds
            .Select(mediaId => assetById[mediaId].ResourceType)
            .ToList();

        var now = DateTimeOffset.UtcNow;
        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = currentUserId,
            Type = MessageRules.ResolveType(attachmentTypes),
            Content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim(),
            IsEncrypted = request.IsEncrypted,
            ClientMessageId = request.ClientMessageId,
            ReplyToMessageId = request.ReplyToMessageId,
            CreatedAt = now
        };

        for (var index = 0; index < mediaIds.Count; index++)
        {
            message.Attachments.Add(new MessageAttachment
            {
                MessageId = message.Id,
                MediaId = mediaIds[index],
                SortOrder = (short)index
            });
        }

        _db.Messages.Add(message);

        // 5) Cập nhật con trỏ tin cuối của hội thoại trong cùng batch SaveChanges mà không phải SELECT lại Conversation.
        var trackedConversation = _db.ChangeTracker
            .Entries<Conversation>()
            .FirstOrDefault(entry => entry.Entity.Id == conversationId)?.Entity;

        if (trackedConversation is null)
        {
            trackedConversation = new Conversation { Id = conversationId };
            _db.Conversations.Attach(trackedConversation);
        }

        trackedConversation.LastMessageId = message.Id;
        trackedConversation.LastMessageAt = now;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Gửi lại cùng client_message_id (idempotent / retry) → trả tin đã lưu.
            _db.ChangeTracker.Clear();
            var concurrentId = await _db.Messages
                .AsNoTracking()
                .Where(m => m.SenderId == currentUserId && m.ClientMessageId == request.ClientMessageId)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (concurrentId is null)
            {
                return OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError);
            }

            var concurrentMessage = await MessageEnrichment.LoadAsync(
                _db, concurrentId.Value, currentUserId, cancellationToken);
            return concurrentMessage is null
                ? OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError)
                : OperationResult<MessageSendResult>.Success(new MessageSendResult(concurrentMessage, false));
        }

        // Gửi tin mới → tự động xoá cờ đánh dấu chưa đọc thủ công (nếu có).
        if (currentMember.IsMarkedUnread)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE conversation_members
                 SET is_marked_unread = FALSE
                 WHERE conversation_id = {conversationId} AND user_id = {currentUserId}
                 """,
                cancellationToken);
        }

        // Dựng DTO trực tiếp từ bộ nhớ (tin vừa tạo chắc chắn chưa có reactions hay forwardedFrom).
        var attachmentDtos = mediaIds
            .Select(mediaId => assetById[mediaId])
            .Select(asset => new MessageAttachmentDto(
                asset.Id,
                asset.Url,
                asset.ThumbnailUrl,
                asset.Width,
                asset.Height,
                asset.ResourceType.ToString(),
                asset.MimeType,
                asset.OriginalFilename,
                asset.SizeBytes,
                asset.DurationSeconds,
                asset.IsEncrypted))
            .ToList();

        var dto = new MessageDto(
            message.Id,
            message.ConversationId,
            message.SenderId,
            message.Type.ToString(),
            message.Content,
            attachmentDtos,
            message.ClientMessageId,
            message.CreatedAt,
            replyToDto,
            ForwardedFrom: null,
            message.EditedAt,
            message.DeletedAt,
            Reactions: [],
            IsEncrypted: message.IsEncrypted);

        // 6) Phát sự kiện thời gian thực tới từng thành viên của hội thoại.
        var memberUserIds = members.Select(m => m.UserId).ToList();
        await _notifier.MessageCreatedAsync(conversationId, memberUserIds, dto, cancellationToken);

        // 7) Push cho người nhận khi không mở app (bỏ qua hội thoại ẩn bằng PIN hoặc đã tắt chuông);
        //    không chặn phản hồi HTTP ở runtime thật.
        var recipientIds = members
            .Where(m => m.UserId != currentUserId && !m.IsHidden && !MuteRules.IsMuted(m.MutedUntil, now))
            .Select(m => m.UserId)
            .ToList();

        if (recipientIds.Count > 0)
        {
            await SendPushForMessageAsync(
                conversationId,
                currentUserId,
                currentMember.DisplayName,
                recipientIds,
                dto,
                cancellationToken);
        }

        return OperationResult<MessageSendResult>.Success(new MessageSendResult(dto, true));
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageDto>> EditAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        EditMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(currentUserId, conversationId, cancellationToken))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var message = await _db.Messages
            .FirstOrDefaultAsync(
                m => m.Id == messageId && m.ConversationId == conversationId,
                cancellationToken);

        if (message is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageNotFound);
        }

        var now = DateTimeOffset.UtcNow;
        var outcome = MessageActionRules.EvaluateEdit(
            message.SenderId,
            currentUserId,
            message.DeletedAt is not null,
            message.Type,
            message.CreatedAt,
            now);

        if (outcome != MessageActionOutcome.Allowed)
        {
            return OperationResult<MessageDto>.Failure(outcome switch
            {
                MessageActionOutcome.NotOwner => ErrorCodes.MessageNotOwned,
                MessageActionOutcome.AlreadyDeleted => ErrorCodes.MessageAlreadyDeleted,
                MessageActionOutcome.NotEditable => ErrorCodes.MessageNotEditable,
                _ => ErrorCodes.MessageEditWindowExpired
            });
        }

        var content = string.IsNullOrWhiteSpace(request.Content) ? null : request.Content.Trim();
        var attachmentCount = await _db.MessageAttachments
            .AsNoTracking()
            .CountAsync(a => a.MessageId == messageId, cancellationToken);

        if (!MessageRules.HasPayload(content, attachmentCount))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageContentRequired);
        }

        if (!MessageRules.IsContentLengthValid(content, request.IsEncrypted))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.ValidationFailed);
        }

        message.Content = content;
        message.IsEncrypted = request.IsEncrypted;
        message.EditedAt = now;
        await _db.SaveChangesAsync(cancellationToken);

        var dto = await LoadEnrichedOrFailAsync(messageId, currentUserId, cancellationToken);
        if (dto is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.InternalError);
        }

        await BroadcastUpdatedAsync(conversationId, dto, cancellationToken);
        return OperationResult<MessageDto>.Success(dto);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageDto>> RecallAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(currentUserId, conversationId, cancellationToken))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var message = await _db.Messages
            .FirstOrDefaultAsync(
                m => m.Id == messageId && m.ConversationId == conversationId,
                cancellationToken);

        if (message is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageNotFound);
        }

        var now = DateTimeOffset.UtcNow;
        var outcome = MessageActionRules.EvaluateRecall(
            message.SenderId,
            currentUserId,
            message.DeletedAt is not null,
            message.Type,
            message.CreatedAt,
            now);

        // Thu hồi lặp lại là vô hại: trả trạng thái hiện tại, không phát lại sự kiện.
        if (outcome == MessageActionOutcome.AlreadyDeleted)
        {
            var current = await LoadEnrichedOrFailAsync(messageId, currentUserId, cancellationToken);
            return current is null
                ? OperationResult<MessageDto>.Failure(ErrorCodes.InternalError)
                : OperationResult<MessageDto>.Success(current);
        }

        if (outcome != MessageActionOutcome.Allowed)
        {
            return OperationResult<MessageDto>.Failure(outcome switch
            {
                MessageActionOutcome.NotOwner => ErrorCodes.MessageNotOwned,
                MessageActionOutcome.NotEditable => ErrorCodes.MessageNotEditable,
                _ => ErrorCodes.MessageRecallWindowExpired
            });
        }

        // Thu hồi mềm: xoá nội dung, giữ dòng để khung "đã thu hồi" đúng chỗ (docs/03 mục 3.3).
        message.Content = null;
        message.EditedAt = null;
        message.DeletedAt = now;

        // Cảm xúc và ghim của tin đã thu hồi không còn ý nghĩa.
        var reactions = await _db.MessageReactions
            .Where(r => r.MessageId == messageId)
            .ToListAsync(cancellationToken);
        if (reactions.Count > 0)
        {
            _db.MessageReactions.RemoveRange(reactions);
        }

        var pin = await _db.PinnedMessages
            .FirstOrDefaultAsync(
                p => p.ConversationId == conversationId && p.MessageId == messageId,
                cancellationToken);
        var pinRemoved = pin is not null;
        if (pin is not null)
        {
            _db.PinnedMessages.Remove(pin);
        }

        await _db.SaveChangesAsync(cancellationToken);

        var dto = await LoadEnrichedOrFailAsync(messageId, currentUserId, cancellationToken);
        if (dto is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.InternalError);
        }

        await BroadcastUpdatedAsync(conversationId, dto, cancellationToken);

        if (pinRemoved)
        {
            await BroadcastPinnedAsync(conversationId, currentUserId, cancellationToken);
        }

        return OperationResult<MessageDto>.Success(dto);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageDto>> AddReactionAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        string reaction,
        CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(currentUserId, conversationId, cancellationToken))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var target = await _db.Messages
            .AsNoTracking()
            .Where(m => m.Id == messageId && m.ConversationId == conversationId)
            .Select(m => new { m.Id, m.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageNotFound);
        }

        if (target.DeletedAt is not null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageAlreadyDeleted);
        }

        var emoji = ReactionCatalog.ToEmoji(reaction);
        if (emoji is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageReactionInvalid);
        }

        var exists = await _db.MessageReactions
            .AnyAsync(
                r => r.MessageId == messageId && r.UserId == currentUserId && r.Emoji == emoji,
                cancellationToken);

        if (!exists)
        {
            _db.MessageReactions.Add(new MessageReaction
            {
                MessageId = messageId,
                UserId = currentUserId,
                Emoji = emoji,
                CreatedAt = DateTimeOffset.UtcNow
            });

            await _db.SaveChangesAsync(cancellationToken);
        }

        var dto = await LoadEnrichedOrFailAsync(messageId, currentUserId, cancellationToken);
        if (dto is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.InternalError);
        }

        if (!exists)
        {
            await BroadcastUpdatedAsync(conversationId, dto, cancellationToken);
        }

        return OperationResult<MessageDto>.Success(dto);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageDto>> RemoveReactionAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        string reaction,
        CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(currentUserId, conversationId, cancellationToken))
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var target = await _db.Messages
            .AsNoTracking()
            .Where(m => m.Id == messageId && m.ConversationId == conversationId)
            .Select(m => new { m.Id, m.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageNotFound);
        }

        if (target.DeletedAt is not null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageAlreadyDeleted);
        }

        var emoji = ReactionCatalog.ToEmoji(reaction);
        if (emoji is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.MessageReactionInvalid);
        }

        var existing = await _db.MessageReactions
            .FirstOrDefaultAsync(
                r => r.MessageId == messageId && r.UserId == currentUserId && r.Emoji == emoji,
                cancellationToken);

        if (existing is not null)
        {
            _db.MessageReactions.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
        }

        var dto = await LoadEnrichedOrFailAsync(messageId, currentUserId, cancellationToken);
        if (dto is null)
        {
            return OperationResult<MessageDto>.Failure(ErrorCodes.InternalError);
        }

        if (existing is not null)
        {
            await BroadcastUpdatedAsync(conversationId, dto, cancellationToken);
        }

        return OperationResult<MessageDto>.Success(dto);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageSendResult>> ForwardAsync(
        Guid currentUserId,
        Guid targetConversationId,
        ForwardMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(currentUserId, targetConversationId, cancellationToken))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (await SocialLookup.IsDirectConversationBlockedAsync(_db, targetConversationId, cancellationToken))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessagingUserBlocked);
        }

        // Trùng client_message_id → trả tin đã chuyển tiếp (idempotent).
        var existingId = await _db.Messages
            .AsNoTracking()
            .Where(m => m.SenderId == currentUserId && m.ClientMessageId == request.ClientMessageId)
            .Select(m => (Guid?)m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingId is not null)
        {
            var existing = await MessageEnrichment.LoadAsync(_db, existingId.Value, currentUserId, cancellationToken);
            return existing is null
                ? OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError)
                : OperationResult<MessageSendResult>.Success(new MessageSendResult(existing, false));
        }

        // Tin nguồn: phải còn hiệu lực và người gọi phải còn là thành viên hội thoại nguồn.
        // Không phải thành viên → 404 để không lộ sự tồn tại của tin (như mọi endpoint khác).
        var source = await _db.Messages
            .AsNoTracking()
            .Include(m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == request.SourceMessageId, cancellationToken);

        if (source is null)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageNotFound);
        }

        if (!await IsMemberAsync(currentUserId, source.ConversationId, cancellationToken))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageNotFound);
        }

        if (source.DeletedAt is not null)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageAlreadyDeleted);
        }

        // Tin hệ thống/cuộc gọi không phải nội dung người dùng → không chuyển tiếp.
        if (!MessageActionRules.IsEditableType(source.Type))
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.MessageNotEditable);
        }

        var now = DateTimeOffset.UtcNow;
        var message = new Message
        {
            ConversationId = targetConversationId,
            SenderId = currentUserId,
            Type = source.Type,
            Content = source.Content,
            IsEncrypted = source.IsEncrypted,
            ClientMessageId = request.ClientMessageId,
            ForwardedFromMessageId = source.Id,
            CreatedAt = now
        };

        foreach (var attachment in source.Attachments.OrderBy(a => a.SortOrder))
        {
            message.Attachments.Add(new MessageAttachment
            {
                MessageId = message.Id,
                MediaId = attachment.MediaId,
                SortOrder = attachment.SortOrder
            });
        }

        _db.Messages.Add(message);

        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(c => c.Id == targetConversationId, cancellationToken);
        if (conversation is null)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.ConversationNotFound);
        }

        conversation.LastMessageId = message.Id;
        conversation.LastMessageAt = now;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _db.ChangeTracker.Clear();
            var concurrentId = await _db.Messages
                .AsNoTracking()
                .Where(m => m.SenderId == currentUserId && m.ClientMessageId == request.ClientMessageId)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (concurrentId is null)
            {
                return OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError);
            }

            var concurrent = await MessageEnrichment.LoadAsync(
                _db, concurrentId.Value, currentUserId, cancellationToken);
            return concurrent is null
                ? OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError)
                : OperationResult<MessageSendResult>.Success(new MessageSendResult(concurrent, false));
        }

        var dto = await MessageEnrichment.LoadAsync(_db, message.Id, currentUserId, cancellationToken);
        if (dto is null)
        {
            return OperationResult<MessageSendResult>.Failure(ErrorCodes.InternalError);
        }

        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             UPDATE conversation_members
             SET is_marked_unread = FALSE
             WHERE conversation_id = {targetConversationId}
               AND user_id = {currentUserId}
               AND is_marked_unread = TRUE
             """,
            cancellationToken);

        var memberUserIds = await GetMemberUserIdsAsync(targetConversationId, cancellationToken);
        await _notifier.MessageCreatedAsync(targetConversationId, memberUserIds, dto, cancellationToken);
        await PushNewMessageAsync(targetConversationId, currentUserId, dto, cancellationToken);

        return OperationResult<MessageSendResult>.Success(new MessageSendResult(dto, true));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<MessageSearchResultDto>>> SearchAsync(
        Guid currentUserId,
        Guid? conversationId,
        string query,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim();
        if (term.Length < 2 || term.Length > 100)
        {
            return OperationResult<PagedList<MessageSearchResultDto>>.Failure(ErrorCodes.ValidationFailed);
        }

        if (conversationId is not null &&
            !await IsMemberAsync(currentUserId, conversationId.Value, cancellationToken))
        {
            return OperationResult<PagedList<MessageSearchResultDto>>.Failure(ErrorCodes.ConversationNotFound);
        }

        var decoded = CursorCodec.TryDecode(cursor);
        if (cursor is not null && decoded is null)
        {
            return OperationResult<PagedList<MessageSearchResultDto>>.Failure(ErrorCodes.MessageInvalidCursor);
        }

        var pageSize = Math.Clamp(limit, 1, 50);
        // Cột đã hạ chữ thường khi tìm → mẫu cũng phải hạ chữ thường, nếu không "HOP" sẽ không khớp.
        var pattern = $"%{term.ToLowerInvariant()}%";

        // Chỉ tin trong hội thoại người dùng CÒN là thành viên (yêu cầu roadmap), chưa thu hồi
        // và mới hơn mốc xoá lịch sử phía người dùng (ClearedAt).
        var baseQuery = from message in _db.Messages.AsNoTracking()
                        join member in _db.ConversationMembers.AsNoTracking()
                            on message.ConversationId equals member.ConversationId
                        where member.UserId == currentUserId
                              && member.LeftAt == null
                              && message.DeletedAt == null
                              && !message.IsEncrypted
                              && (member.ClearedAt == null || message.CreatedAt > member.ClearedAt)
                        select message;

        if (conversationId is not null)
        {
            var id = conversationId.Value;
            baseQuery = baseQuery.Where(message => message.ConversationId == id);
        }

        // Gõ không dấu vẫn khớp: bỏ dấu + chữ thường ở CẢ cột và mẫu (quyết định D5).
        baseQuery = baseQuery.Where(message =>
            message.Content != null &&
            EF.Functions.Like(
                CominkDbFunctions.ImmutableUnaccent(message.Content.ToLower()),
                CominkDbFunctions.ImmutableUnaccent(pattern)));

        if (decoded is not null)
        {
            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            baseQuery = baseQuery.Where(message =>
                message.CreatedAt < cursorCreatedAt ||
                (message.CreatedAt == cursorCreatedAt && message.Id.CompareTo(cursorId) < 0));
        }

        var rows = await baseQuery
            .OrderByDescending(message => message.CreatedAt)
            .ThenByDescending(message => message.Id)
            .Take(pageSize + 1)
            .Select(message => new
            {
                message.Id,
                message.ConversationId,
                message.SenderId,
                message.Content,
                message.CreatedAt,
                SenderDisplayName = message.Sender.Profile == null
                    ? message.Sender.UserName
                    : message.Sender.Profile.DisplayName
            })
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var pageRows = hasMore ? rows.Take(pageSize).ToList() : rows;
        var pageConversationIds = pageRows.Select(row => row.ConversationId).Distinct().ToList();

        var conversationRows = await _db.Conversations
            .AsNoTracking()
            .Where(conversation => pageConversationIds.Contains(conversation.Id))
            .Select(conversation => new { conversation.Id, conversation.Type, conversation.Title })
            .ToListAsync(cancellationToken);

        var peerRows = await _db.ConversationMembers
            .AsNoTracking()
            .Where(member => pageConversationIds.Contains(member.ConversationId) &&
                             member.UserId != currentUserId &&
                             member.LeftAt == null)
            .Select(member => new
            {
                member.ConversationId,
                member.User.UserName,
                DisplayName = member.User.Profile == null ? member.User.UserName : member.User.Profile.DisplayName
            })
            .ToListAsync(cancellationToken);

        var items = pageRows.Select(row =>
        {
            var conversation = conversationRows.FirstOrDefault(c => c.Id == row.ConversationId);
            var peer = peerRows.FirstOrDefault(member => member.ConversationId == row.ConversationId);

            return new MessageSearchResultDto(
                row.Id,
                row.ConversationId,
                conversation?.Type == ConversationType.Group ? conversation.Title : null,
                (conversation?.Type ?? ConversationType.Direct).ToString(),
                conversation?.Type == ConversationType.Direct
                    ? (peer?.DisplayName ?? peer?.UserName)
                    : null,
                row.SenderId,
                row.SenderDisplayName ?? string.Empty,
                MessagingMapping.Preview(row.Content, 200),
                row.CreatedAt);
        }).ToList();

        var nextCursor = hasMore && pageRows.Count > 0
            ? CursorCodec.Encode(pageRows[^1].CreatedAt, pageRows[^1].Id)
            : null;

        return OperationResult<PagedList<MessageSearchResultDto>>.Success(
            new PagedList<MessageSearchResultDto>(items, nextCursor, hasMore));
    }

    /// <inheritdoc />
    public async Task<OperationResult<MessageContextDto>> GetContextAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var (isMember, clearedAt) = await GetMemberAccessAsync(currentUserId, conversationId, cancellationToken);
        if (!isMember)
        {
            return OperationResult<MessageContextDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        var target = await _db.Messages
            .AsNoTracking()
            .Where(message => message.Id == messageId &&
                              message.ConversationId == conversationId &&
                              (clearedAt == null || message.CreatedAt > clearedAt))
            .Select(message => new { message.Id, message.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return OperationResult<MessageContextDto>.Failure(ErrorCodes.MessageNotFound);
        }

        // Cửa sổ quanh tin đích: một nửa phía trước, một nửa phía sau (tối thiểu 3, tối đa 51 tin).
        var pageSize = Math.Clamp(limit, 3, 51);
        var beforeCount = pageSize / 2;
        var afterCount = pageSize - beforeCount - 1;

        var before = await _db.Messages
            .AsNoTracking()
            .Where(message => message.ConversationId == conversationId &&
                              (clearedAt == null || message.CreatedAt > clearedAt) &&
                              (message.CreatedAt < target.CreatedAt ||
                               (message.CreatedAt == target.CreatedAt && message.Id.CompareTo(target.Id) < 0)))
            .OrderByDescending(message => message.CreatedAt)
            .ThenByDescending(message => message.Id)
            .Take(beforeCount + 1)
            .Include(message => message.Attachments)
            .ThenInclude(attachment => attachment.Media)
            .ToListAsync(cancellationToken);

        var hasMoreBefore = before.Count > beforeCount;
        var beforePage = before.Take(beforeCount).Reverse().ToList();

        var targetMessage = await _db.Messages
            .AsNoTracking()
            .Include(message => message.Attachments)
            .ThenInclude(attachment => attachment.Media)
            .FirstAsync(message => message.Id == messageId, cancellationToken);

        var after = await _db.Messages
            .AsNoTracking()
            .Where(message => message.ConversationId == conversationId &&
                              (clearedAt == null || message.CreatedAt > clearedAt) &&
                              (message.CreatedAt > target.CreatedAt ||
                               (message.CreatedAt == target.CreatedAt && message.Id.CompareTo(target.Id) > 0)))
            .OrderBy(message => message.CreatedAt)
            .ThenBy(message => message.Id)
            .Take(afterCount + 1)
            .Include(message => message.Attachments)
            .ThenInclude(attachment => attachment.Media)
            .ToListAsync(cancellationToken);

        var hasMoreAfter = after.Count > afterCount;
        var window = beforePage.Concat([targetMessage]).Concat(after.Take(afterCount)).ToList();
        var items = await MessageEnrichment.EnrichAsync(_db, window, currentUserId, cancellationToken);

        return OperationResult<MessageContextDto>.Success(
            new MessageContextDto(items, hasMoreBefore, hasMoreAfter));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<MessageDto>>> GetHistoryAsync(
        Guid currentUserId,
        Guid conversationId,
        string? before,
        string? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var (isMember, clearedAt) = await GetMemberAccessAsync(currentUserId, conversationId, cancellationToken);
        if (!isMember)
        {
            return OperationResult<PagedList<MessageDto>>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (before is not null && after is not null)
        {
            return OperationResult<PagedList<MessageDto>>.Failure(ErrorCodes.ValidationFailed);
        }

        var pageSize = Math.Clamp(limit, 1, 50);

        // Đồng bộ sau khi mất kết nối: lấy tin MỚI HƠN con trỏ, cũ nhất trước.
        if (after is not null)
        {
            var afterCursor = CursorCodec.TryDecode(after);
            if (afterCursor is null)
            {
                return OperationResult<PagedList<MessageDto>>.Failure(ErrorCodes.MessageInvalidCursor);
            }

            var afterCreatedAt = afterCursor.Value.CreatedAt;
            var afterId = afterCursor.Value.Id;

            var newRows = await _db.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId &&
                            (clearedAt == null || m.CreatedAt > clearedAt))
                .Where(m => m.CreatedAt > afterCreatedAt ||
                            (m.CreatedAt == afterCreatedAt && m.Id.CompareTo(afterId) > 0))
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .Take(pageSize + 1)
                .Include(m => m.Attachments)
                .ThenInclude(a => a.Media)
                .ToListAsync(cancellationToken);

            var hasMoreNew = newRows.Count > pageSize;
            var newPage = hasMoreNew ? newRows.Take(pageSize).ToList() : newRows;
            var newItems = await MessageEnrichment.EnrichAsync(_db, newPage, currentUserId, cancellationToken);
            var nextNewCursor = hasMoreNew && newPage.Count > 0
                ? CursorCodec.Encode(newPage[^1].CreatedAt, newPage[^1].Id)
                : null;

            return OperationResult<PagedList<MessageDto>>.Success(
                new PagedList<MessageDto>(newItems, nextNewCursor, hasMoreNew));
        }

        var query = _db.Messages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId &&
                        (clearedAt == null || m.CreatedAt > clearedAt));

        if (before is not null)
        {
            var beforeCursor = CursorCodec.TryDecode(before);
            if (beforeCursor is null)
            {
                return OperationResult<PagedList<MessageDto>>.Failure(ErrorCodes.MessageInvalidCursor);
            }

            var beforeCreatedAt = beforeCursor.Value.CreatedAt;
            var beforeId = beforeCursor.Value.Id;
            query = query.Where(m => m.CreatedAt < beforeCreatedAt ||
                                     (m.CreatedAt == beforeCreatedAt && m.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(pageSize + 1)
            .Include(m => m.Attachments)
            .ThenInclude(a => a.Media)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var page = hasMore ? rows.Take(pageSize).ToList() : rows;
        var items = await MessageEnrichment.EnrichAsync(_db, page, currentUserId, cancellationToken);
        var nextCursor = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id)
            : null;

        return OperationResult<PagedList<MessageDto>>.Success(
            new PagedList<MessageDto>(items, nextCursor, hasMore));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<ConversationMediaItemDto>>> GetMediaAsync(
        Guid currentUserId,
        Guid conversationId,
        string? cursor,
        int limit,
        string? resourceType = null,
        CancellationToken cancellationToken = default)
    {
        var (isMember, clearedAt) = await GetMemberAccessAsync(currentUserId, conversationId, cancellationToken);
        if (!isMember)
        {
            return OperationResult<PagedList<ConversationMediaItemDto>>.Failure(ErrorCodes.ConversationNotFound);
        }

        MediaResourceType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(resourceType) &&
            !string.Equals(resourceType, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (!Enum.TryParse<MediaResourceType>(resourceType, ignoreCase: true, out var parsedType))
            {
                return OperationResult<PagedList<ConversationMediaItemDto>>.Failure(ErrorCodes.ValidationFailed);
            }

            typeFilter = parsedType;
        }

        var pageSize = Math.Clamp(limit, 1, 50);
        var query = _db.Messages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId &&
                        m.DeletedAt == null &&
                        (clearedAt == null || m.CreatedAt > clearedAt) &&
                        m.Attachments.Any(a =>
                            a.Media.DeletedAt == null &&
                            (!typeFilter.HasValue || a.Media.ResourceType == typeFilter.Value)));

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            var decoded = CursorCodec.TryDecode(cursor);
            if (decoded is null)
            {
                return OperationResult<PagedList<ConversationMediaItemDto>>.Failure(ErrorCodes.MessageInvalidCursor);
            }

            var cursorCreatedAt = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            query = query.Where(m => m.CreatedAt < cursorCreatedAt ||
                                     (m.CreatedAt == cursorCreatedAt && m.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(pageSize + 1)
            .Select(m => new
            {
                m.Id,
                m.SenderId,
                SenderDisplayName = m.Sender.Profile != null
                    ? m.Sender.Profile.DisplayName
                    : (m.Sender.UserName ?? string.Empty),
                m.CreatedAt,
                Attachments = m.Attachments
                    .Where(a => a.Media.DeletedAt == null &&
                                (!typeFilter.HasValue || a.Media.ResourceType == typeFilter.Value))
                    .OrderBy(a => a.SortOrder)
                    .Select(a => new
                    {
                        a.MediaId,
                        a.Media.Url,
                        a.Media.ThumbnailUrl,
                        a.Media.Width,
                        a.Media.Height,
                        a.Media.ResourceType,
                        a.Media.MimeType,
                        a.Media.OriginalFilename,
                        a.Media.SizeBytes,
                        a.Media.DurationSeconds,
                        a.Media.IsEncrypted
                    })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        var pageRows = hasMore ? rows.Take(pageSize).ToList() : rows;

        var items = new List<ConversationMediaItemDto>();
        foreach (var row in pageRows)
        {
            foreach (var attachment in row.Attachments)
            {
                items.Add(new ConversationMediaItemDto(
                    attachment.MediaId,
                    row.Id,
                    row.SenderId,
                    row.SenderDisplayName,
                    attachment.Url,
                    attachment.ThumbnailUrl,
                    attachment.Width,
                    attachment.Height,
                    row.CreatedAt,
                    attachment.ResourceType.ToString(),
                    attachment.MimeType,
                    attachment.OriginalFilename,
                    attachment.SizeBytes,
                    attachment.DurationSeconds,
                    attachment.IsEncrypted));
            }
        }

        var nextCursor = hasMore && pageRows.Count > 0
            ? CursorCodec.Encode(pageRows[^1].CreatedAt, pageRows[^1].Id)
            : null;

        return OperationResult<PagedList<ConversationMediaItemDto>>.Success(
            new PagedList<ConversationMediaItemDto>(items, nextCursor, hasMore));
    }

    private async Task<(bool IsMember, DateTimeOffset? ClearedAt)> GetMemberAccessAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var member = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null)
            .Select(m => new { m.ClearedAt })
            .FirstOrDefaultAsync(cancellationToken);

        return member is null ? (false, null) : (true, member.ClearedAt);
    }

    private Task<bool> IsMemberAsync(Guid currentUserId, Guid conversationId, CancellationToken cancellationToken) =>
        _db.ConversationMembers
            .AsNoTracking()
            .AnyAsync(
                m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null,
                cancellationToken);

    private Task<List<Guid>> GetMemberUserIdsAsync(Guid conversationId, CancellationToken cancellationToken) =>
        _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.LeftAt == null)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

    private Task<MessageDto?> LoadEnrichedOrFailAsync(
        Guid messageId,
        Guid currentUserId,
        CancellationToken cancellationToken) =>
        MessageEnrichment.LoadAsync(_db, messageId, currentUserId, cancellationToken);

    private async Task BroadcastUpdatedAsync(
        Guid conversationId,
        MessageDto message,
        CancellationToken cancellationToken)
    {
        var memberUserIds = await GetMemberUserIdsAsync(conversationId, cancellationToken);
        await _notifier.MessageUpdatedAsync(conversationId, memberUserIds, message, cancellationToken);
    }

    private async Task BroadcastPinnedAsync(
        Guid conversationId,
        Guid currentUserId,
        CancellationToken cancellationToken)
    {
        var memberUserIds = await GetMemberUserIdsAsync(conversationId, cancellationToken);
        var pinned = await PinnedMessagesLoader.LoadAsync(_db, conversationId, currentUserId, cancellationToken);
        await _notifier.PinnedMessagesChangedAsync(conversationId, memberUserIds, pinned, cancellationToken);
    }

    /// <summary>
    /// Gửi push cho người nhận khi chuyển tiếp tin nhắn (tải danh sách thành viên chưa tắt thông báo).
    /// </summary>
    private async Task PushNewMessageAsync(
        Guid conversationId,
        Guid senderId,
        MessageDto dto,
        CancellationToken cancellationToken)
    {
        if (_notifications is null && _scopeFactory is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var members = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.LeftAt == null && m.UserId != senderId)
            .Select(m => new { m.UserId, m.MutedUntil, m.IsHidden })
            .ToListAsync(cancellationToken);

        var recipientIds = members
            .Where(m => !m.IsHidden && !MuteRules.IsMuted(m.MutedUntil, now))
            .Select(m => m.UserId)
            .ToList();

        if (recipientIds.Count == 0)
        {
            return;
        }

        var senderDisplayName = await _db.UserProfiles
            .AsNoTracking()
            .Where(p => p.UserId == senderId)
            .Select(p => p.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        await SendPushForMessageAsync(
            conversationId,
            senderId,
            senderDisplayName,
            recipientIds,
            dto,
            cancellationToken);
    }

    private async Task SendPushForMessageAsync(
        Guid conversationId,
        Guid senderId,
        string? senderDisplayName,
        IReadOnlyCollection<Guid> recipientIds,
        MessageDto dto,
        CancellationToken cancellationToken)
    {
        if (_notifications is null && _scopeFactory is null)
        {
            return;
        }

        var senderName = string.IsNullOrWhiteSpace(senderDisplayName) ? "Comink" : senderDisplayName!;
        var fallbackLabel = dto.Type switch
        {
            "Video" => "Video",
            "File" => "Tệp đính kèm",
            _ => "Ảnh"
        };
        var preview = dto.IsEncrypted
            ? "🔒 Tin nhắn được mã hóa đầu cuối"
            : string.IsNullOrWhiteSpace(dto.Content)
                ? (dto.Attachments.Count > 0 ? fallbackLabel : "Tin nhắn mới")
                : dto.Content!;
        var pushBody = $"{senderName}: {preview}";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = "Message",
            ["conversationId"] = conversationId.ToString(),
            ["messageId"] = dto.Id.ToString(),
            ["senderId"] = senderId.ToString(),
        };

        if (_scopeFactory is not null)
        {
            _ = DispatchPushInBackgroundAsync(recipientIds, pushBody, pushData);
        }
        else if (_notifications is not null)
        {
            await _notifications.PushToUsersAsync(
                recipientIds,
                "Tin nhắn mới",
                pushBody,
                pushData,
                highPriority: true,
                cancellationToken);
        }
    }

    /// <summary>
    /// Gửi push trên scope DI độc lập để không chặn phản hồi HTTP gửi tin nhắn.
    /// </summary>
    private async Task DispatchPushInBackgroundAsync(
        IReadOnlyCollection<Guid> recipientIds,
        string body,
        IReadOnlyDictionary<string, string> data)
    {
        if (_scopeFactory is null)
        {
            return;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var notifications = scope.ServiceProvider.GetService<INotificationService>();
            if (notifications is null)
            {
                return;
            }

            await notifications.PushToUsersAsync(
                recipientIds,
                "Tin nhắn mới",
                body,
                data,
                highPriority: true,
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception, "Không gửi được push nền cho tin nhắn mới");
        }
    }

    /// <summary>Lỗi vi phạm ràng buộc duy nhất của PostgreSQL (SqlState 23505).</summary>
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: "23505" };
}
