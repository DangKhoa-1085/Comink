// Nghiệp vụ hội thoại (docs/05_api_contract.md mục 8.2–8.4).
using Comink.Application.Common;
using Comink.Application.Messaging.Abstractions;
using Comink.Application.Messaging.Dtos;
using Comink.Domain.Enums;
using Comink.Domain.Messaging;
using Comink.Infrastructure.Identity;
using Comink.Infrastructure.Persistence;
using Comink.Infrastructure.Persistence.Entities;
using Comink.Infrastructure.Social;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Comink.Infrastructure.Messaging;

/// <summary>
/// Mở và đọc hội thoại. Giai đoạn 3 chỉ có chat riêng 1–1, mỗi cặp người đúng một hội thoại
/// (khoá <c>direct_key</c> + chỉ mục duy nhất có điều kiện).
/// </summary>
public class ConversationService : IConversationService
{
    private static readonly PasswordHasher<string> HiddenPinHasher = new();

    private readonly ApplicationDbContext _db;
    private readonly IPresenceService _presence;
    private readonly IChatNotifier _notifier;

    public ConversationService(
        ApplicationDbContext db,
        IPresenceService presence,
        IChatNotifier notifier)
    {
        _db = db;
        _presence = presence;
        _notifier = notifier;
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationOpenResult>> OpenDirectAsync(
        Guid currentUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (ConversationRules.IsSelfConversation(currentUserId, targetUserId))
        {
            return OperationResult<ConversationOpenResult>.Failure(ErrorCodes.MessagingCannotMessageSelf);
        }

        // Không mở được hội thoại với tài khoản Admin (trừ khi người gửi là Admin) — 404 để ẩn.
        if (!await AdminAccounts.IsActiveAndInteractableAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<ConversationOpenResult>.Failure(ErrorCodes.NotFound);
        }

        if (await SocialLookup.IsBlockedEitherWayAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<ConversationOpenResult>.Failure(ErrorCodes.MessagingUserBlocked);
        }

        // Kiểm tra cài đặt quyền riêng tư ai được phép nhắn tin cho người nhận.
        var whoCanMessage = await _db.UserSettings
            .AsNoTracking()
            .Where(s => s.UserId == targetUserId)
            .Select(s => s.WhoCanMessage)
            .FirstOrDefaultAsync(cancellationToken) ?? "Friends";

        if (string.Equals(whoCanMessage, "Nobody", StringComparison.Ordinal))
        {
            return OperationResult<ConversationOpenResult>.Failure(ErrorCodes.PrivacyMessageRestricted);
        }

        if (!string.Equals(whoCanMessage, "Everyone", StringComparison.Ordinal) &&
            !await SocialLookup.AreFriendsAsync(_db, currentUserId, targetUserId, cancellationToken))
        {
            return OperationResult<ConversationOpenResult>.Failure(ErrorCodes.MessagingNotFriends);
        }

        var directKey = ConversationRules.BuildDirectKey(currentUserId, targetUserId);
        var existingId = await _db.Conversations
            .AsNoTracking()
            .Where(c => c.Type == ConversationType.Direct && c.DirectKey == directKey)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingId is not null)
        {
            // Đã có hội thoại → trả lại với WasCreated = false để API trả 200 (không phải 201).
            return await WrapAsync(currentUserId, existingId.Value, false, cancellationToken);
        }

        var conversation = new Conversation
        {
            Type = ConversationType.Direct,
            DirectKey = directKey,
            CreatedBy = currentUserId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        conversation.Members.Add(new ConversationMember
        {
            ConversationId = conversation.Id,
            UserId = currentUserId,
            Role = MemberRole.Member,
            JoinedAt = conversation.CreatedAt
        });
        conversation.Members.Add(new ConversationMember
        {
            ConversationId = conversation.Id,
            UserId = targetUserId,
            Role = MemberRole.Member,
            JoinedAt = conversation.CreatedAt
        });

        _db.Conversations.Add(conversation);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Hai client bấm "Nhắn tin" cùng lúc → bên thua lấy hội thoại vừa được tạo.
            _db.ChangeTracker.Clear();
            var concurrentId = await _db.Conversations
                .AsNoTracking()
                .Where(c => c.Type == ConversationType.Direct && c.DirectKey == directKey)
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);

            return concurrentId is null
                ? OperationResult<ConversationOpenResult>.Failure(ErrorCodes.InternalError)
                : await WrapAsync(currentUserId, concurrentId.Value, false, cancellationToken);
        }

        return await WrapAsync(currentUserId, conversation.Id, true, cancellationToken);
    }

    /// <summary>Đọc lại hội thoại vừa tạo/tìm thấy và gắn cờ <paramref name="wasCreated"/>.</summary>
    private async Task<OperationResult<ConversationOpenResult>> WrapAsync(
        Guid currentUserId,
        Guid conversationId,
        bool wasCreated,
        CancellationToken cancellationToken)
    {
        var inner = await GetByIdAsync(currentUserId, conversationId, cancellationToken);

        return inner.Succeeded && inner.Value is not null
            ? OperationResult<ConversationOpenResult>.Success(
                new ConversationOpenResult(inner.Value, wasCreated))
            : OperationResult<ConversationOpenResult>.Failure(
                inner.ErrorCode ?? ErrorCodes.InternalError);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationDto>> CreateGroupAsync(
        Guid currentUserId,
        CreateGroupConversationRequest request,
        CancellationToken cancellationToken = default)
    {
        // Bỏ chính mình nếu client lỡ gửi kèm; khử trùng lặp.
        var inviteeIds = request.ParticipantIds
            .Where(id => id != currentUserId)
            .Distinct()
            .ToList();

        var memberCount = inviteeIds.Count + 1;
        if (!ConversationRules.IsGroupSizeValid(memberCount))
        {
            return OperationResult<ConversationDto>.Failure(
                memberCount < ConversationRules.MinGroupMembers
                    ? ErrorCodes.MessagingGroupTooFew
                    : ErrorCodes.MessagingGroupTooMany);
        }

        // Chỉ mời được bạn bè còn hoạt động (cùng quy tắc D1 với chat 1–1).
        foreach (var inviteeId in inviteeIds)
        {
            // Không mời được tài khoản Admin vào nhóm (trừ khi người tạo là Admin).
            if (!await AdminAccounts.IsActiveAndInteractableAsync(_db, currentUserId, inviteeId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.NotFound);
            }

            if (await SocialLookup.IsBlockedEitherWayAsync(_db, currentUserId, inviteeId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.MessagingUserBlocked);
            }

            if (!await SocialLookup.AreFriendsAsync(_db, currentUserId, inviteeId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.MessagingNotFriends);
            }
        }

        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation
        {
            Type = ConversationType.Group,
            Title = request.Name.Trim(),
            CreatedBy = currentUserId,
            CreatedAt = now
        };

        // Người tạo là Owner; người được mời là Member.
        conversation.Members.Add(new ConversationMember
        {
            ConversationId = conversation.Id,
            UserId = currentUserId,
            Role = MemberRole.Owner,
            JoinedAt = now
        });

        foreach (var inviteeId in inviteeIds)
        {
            conversation.Members.Add(new ConversationMember
            {
                ConversationId = conversation.Id,
                UserId = inviteeId,
                Role = MemberRole.Member,
                JoinedAt = now
            });
        }

        _db.Conversations.Add(conversation);
        await _db.SaveChangesAsync(cancellationToken);

        // Trả chi tiết để client có ngay danh sách thành viên.
        return await GetByIdAsync(currentUserId, conversation.Id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<OperationResult<PagedList<ConversationSummaryDto>>> GetMyConversationsAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetMyConversationsAsync(currentUserId, cursor, limit, category: null, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<PagedList<ConversationSummaryDto>>> GetMyConversationsAsync(
        Guid currentUserId,
        string? cursor,
        int limit,
        string? category,
        CancellationToken cancellationToken = default)
    {
        if (!ConversationRules.IsValidCategory(category))
        {
            return OperationResult<PagedList<ConversationSummaryDto>>.Failure(ErrorCodes.ValidationFailed);
        }

        var pageSize = Math.Clamp(limit, 1, 50);
        var decoded = CursorCodec.TryDecode(cursor);
        if (cursor is not null && decoded is null)
        {
            return OperationResult<PagedList<ConversationSummaryDto>>.Failure(ErrorCodes.MessageInvalidCursor);
        }

        // Lọc theo từng thành viên hiện tại: chưa rời nhóm, không bị ẩn, thoả thẻ phân loại & mốc ClearedAt.
        // Giữ projection sang record ở bước cuối cùng để EF Core dịch toàn bộ WHERE/ORDER BY sang SQL.
        var baseQuery =
            from c in _db.Conversations.AsNoTracking()
            join m in _db.ConversationMembers.AsNoTracking()
                on c.Id equals m.ConversationId
            where m.UserId == currentUserId
                  && m.LeftAt == null
                  && !m.IsHidden
                  && (c.Type == ConversationType.Direct || c.Type == ConversationType.Group)
                  && (category == null || m.Category == category)
                  && (m.ClearedAt == null || (c.LastMessageAt != null && c.LastMessageAt > m.ClearedAt))
            select new { Conversation = c, Member = m };

        List<ConversationListRow> pinnedRows = [];
        if (decoded is null)
        {
            // Trang đầu: đưa các hội thoại đã ghim lên đầu danh sách (tối đa 5 cuộc).
            pinnedRows = await baseQuery
                .Where(x => x.Member.PinnedAt != null)
                .OrderByDescending(x => x.Member.PinnedAt)
                .ThenByDescending(x => x.Conversation.Id)
                .Select(x => new ConversationListRow(
                    x.Conversation.Id,
                    x.Conversation.Type,
                    x.Conversation.Title,
                    x.Conversation.AvatarUrl,
                    x.Conversation.LastMessageId,
                    x.Conversation.LastMessageAt,
                    x.Conversation.CreatedAt,
                    x.Member.MutedUntil,
                    x.Member.PinnedAt,
                    x.Member.Category,
                    x.Member.IsMarkedUnread,
                    x.Member.IsHidden,
                    x.Member.ClearedAt))
                .ToListAsync(cancellationToken);
        }

        var nonPinnedQuery = baseQuery.Where(x => x.Member.PinnedAt == null);
        if (decoded is not null)
        {
            var cursorKey = decoded.Value.CreatedAt;
            var cursorId = decoded.Value.Id;
            nonPinnedQuery = nonPinnedQuery.Where(x =>
                (x.Conversation.LastMessageAt ?? x.Conversation.CreatedAt) < cursorKey ||
                ((x.Conversation.LastMessageAt ?? x.Conversation.CreatedAt) == cursorKey &&
                 x.Conversation.Id.CompareTo(cursorId) < 0));
        }

        var remainingTake = decoded is null
            ? Math.Max(1, pageSize - pinnedRows.Count)
            : pageSize;

        var nonPinnedRows = await nonPinnedQuery
            .OrderByDescending(x => x.Conversation.LastMessageAt ?? x.Conversation.CreatedAt)
            .ThenByDescending(x => x.Conversation.Id)
            .Take(remainingTake + 1)
            .Select(x => new ConversationListRow(
                x.Conversation.Id,
                x.Conversation.Type,
                x.Conversation.Title,
                x.Conversation.AvatarUrl,
                x.Conversation.LastMessageId,
                x.Conversation.LastMessageAt,
                x.Conversation.CreatedAt,
                x.Member.MutedUntil,
                x.Member.PinnedAt,
                x.Member.Category,
                x.Member.IsMarkedUnread,
                x.Member.IsHidden,
                x.Member.ClearedAt))
            .ToListAsync(cancellationToken);

        var hasMore = nonPinnedRows.Count > remainingTake;
        var pageNonPinned = hasMore ? nonPinnedRows.Take(remainingTake).ToList() : nonPinnedRows;
        var pageRows = pinnedRows.Concat(pageNonPinned).ToList();

        var items = await BuildSummariesAsync(currentUserId, pageRows, cancellationToken);

        var nextCursor = hasMore && pageNonPinned.Count > 0
            ? CursorCodec.Encode(
                pageNonPinned[^1].LastMessageAt ?? pageNonPinned[^1].CreatedAt,
                pageNonPinned[^1].Id)
            : null;

        return OperationResult<PagedList<ConversationSummaryDto>>.Success(
            new PagedList<ConversationSummaryDto>(items, nextCursor, hasMore));
    }

    private async Task<List<ConversationSummaryDto>> BuildSummariesAsync(
        Guid currentUserId,
        IReadOnlyList<ConversationListRow> pageRows,
        CancellationToken cancellationToken)
    {
        if (pageRows.Count == 0)
        {
            return [];
        }

        var conversationIds = pageRows.Select(r => r.Id).ToList();
        var now = DateTimeOffset.UtcNow;

        // Người còn lại trong hội thoại 1–1 (một truy vấn, không N+1).
        var peers = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.UserId != currentUserId)
            .Select(m => new
            {
                m.ConversationId,
                m.UserId,
                m.User.UserName,
                DisplayName = m.User.Profile == null ? m.User.UserName : m.User.Profile.DisplayName,
                AvatarUrl = m.User.Profile == null ? null : m.User.Profile.AvatarUrl
            })
            .ToListAsync(cancellationToken);

        // Số thành viên còn hoạt động của từng hội thoại (một truy vấn, dùng cho cả 1–1 và nhóm).
        var memberCounts = await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.LeftAt == null)
            .GroupBy(m => m.ConversationId)
            .Select(g => new { ConversationId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var lastMessageIds = pageRows
            .Where(r => r.LastMessageId is not null)
            .Select(r => r.LastMessageId!.Value)
            .ToList();

        var lastMessages = await _db.Messages
            .AsNoTracking()
            .Where(m => lastMessageIds.Contains(m.Id))
            .Select(m => new { m.Id, m.SenderId, m.Content, m.Type, m.CreatedAt, m.DeletedAt, m.IsEncrypted })
            .ToListAsync(cancellationToken);

        // Trạng thái online của "người còn lại" trong chat 1–1 (một lượt hỏi Redis).
        var peerUserIds = peers.Select(p => p.UserId).Distinct().ToList();
        var presenceByUser = await _presence.GetStatusesAsync(peerUserIds, cancellationToken);
        var hiddenPresenceUserIds = peerUserIds.Count == 0
            ? []
            : await _db.UserSettings
                .AsNoTracking()
                .Where(s => peerUserIds.Contains(s.UserId) && !s.ShowOnlineStatus)
                .Select(s => s.UserId)
                .ToHashSetAsync(cancellationToken);

        // Số tin chưa đọc thật: chỉ tính các tin sau cả mốc đọc và mốc xóa lịch sử phía tôi.
        var unreadRows = await (
                from message in _db.Messages.AsNoTracking()
                join member in _db.ConversationMembers.AsNoTracking()
                    on message.ConversationId equals member.ConversationId
                where member.UserId == currentUserId
                      && conversationIds.Contains(message.ConversationId)
                      && message.SenderId != currentUserId
                      && (member.ClearedAt == null || message.CreatedAt > member.ClearedAt)
                      && (member.LastReadAt == null
                          || message.CreatedAt > member.LastReadAt
                          || (message.CreatedAt == member.LastReadAt
                              && member.LastReadMessageId != null
                              && message.Id.CompareTo(member.LastReadMessageId.Value) > 0))
                group message by message.ConversationId
                into grouped
                select new { ConversationId = grouped.Key, Count = grouped.Count() })
            .ToListAsync(cancellationToken);

        var unreadByConversation = unreadRows.ToDictionary(row => row.ConversationId, row => row.Count);

        return pageRows.Select(row =>
        {
            var peer = row.Type == ConversationType.Direct
                ? peers.FirstOrDefault(p => p.ConversationId == row.Id)
                : null;
            var last = lastMessages.FirstOrDefault(m => m.Id == row.LastMessageId);
            if (last is not null && row.ClearedAt is not null && last.CreatedAt <= row.ClearedAt)
            {
                last = null;
            }

            var memberCount = memberCounts.FirstOrDefault(x => x.ConversationId == row.Id)?.Count ?? 0;
            var hidePeerPresence = peer is not null && hiddenPresenceUserIds.Contains(peer.UserId);
            var peerPresence = peer is null || hidePeerPresence ? null : presenceByUser.GetValueOrDefault(peer.UserId);

            return new ConversationSummaryDto(
                row.Id,
                row.Type.ToString(),
                row.Title,
                peer is null
                    ? null
                    : new ConversationPeerDto(
                        peer.UserId,
                        peer.UserName ?? string.Empty,
                        peer.DisplayName ?? string.Empty,
                        peer.AvatarUrl,
                        peerPresence?.IsOnline ?? false,
                        peerPresence?.LastSeenAt),
                last is null
                    ? null
                    : new ConversationLastMessageDto(
                        last.Id,
                        last.SenderId,
                        MessagingMapping.Preview(last.Content, isEncrypted: last.IsEncrypted),
                        last.Type.ToString(),
                        last.CreatedAt,
                        last.DeletedAt is not null,
                        last.IsEncrypted),
                unreadByConversation.GetValueOrDefault(row.Id),
                memberCount,
                MuteRules.IsMuted(row.MutedUntil, now),
                row.MutedUntil,
                row.AvatarUrl,
                row.PinnedAt is not null,
                row.PinnedAt,
                row.Category,
                row.IsMarkedUnread,
                row.IsHidden);
        }).ToList();
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationDto>> GetByIdAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .AsNoTracking()
            .Include(c => c.Members)
            .ThenInclude(m => m.User)
            .ThenInclude(u => u.Profile)
            .Include(c => c.LastMessage)
            .ThenInclude(m => m!.Attachments)
            .ThenInclude(a => a.Media)
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        // Người ngoài nhận 404 thay vì 403 để không lộ sự tồn tại của hội thoại.
        if (conversation is null ||
            conversation.Members.All(m => m.UserId != currentUserId || m.LeftAt is not null))
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        // Chỉ hiển thị thành viên còn trong nhóm (LeftAt == null), ưu tiên nhóm trưởng lên đầu.
        var activeMembers = conversation.Members
            .Where(m => m.LeftAt is null)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.JoinedAt)
            .ToList();

        var activeUserIds = activeMembers.Select(m => m.UserId).ToList();
        var presenceByUser = await _presence.GetStatusesAsync(activeUserIds, cancellationToken);
        var hiddenPresenceUserIds = activeUserIds.Count == 0
            ? []
            : await _db.UserSettings
                .AsNoTracking()
                .Where(s => activeUserIds.Contains(s.UserId) && !s.ShowOnlineStatus)
                .Select(s => s.UserId)
                .ToHashSetAsync(cancellationToken);

        var members = activeMembers
            .Select(m =>
            {
                var hidePresence = m.UserId != currentUserId && hiddenPresenceUserIds.Contains(m.UserId);
                var presence = hidePresence ? null : presenceByUser.GetValueOrDefault(m.UserId);
                return new ConversationMemberDto(
                    m.UserId,
                    m.User.UserName ?? string.Empty,
                    m.User.Profile?.DisplayName ?? m.User.UserName ?? string.Empty,
                    m.User.Profile?.AvatarUrl,
                    presence?.IsOnline ?? false,
                    presence?.LastSeenAt,
                    m.LastReadMessageId,
                    m.LastReadAt,
                    m.Role.ToString());
            })
            .ToList();

        var callerMember = conversation.Members.First(m => m.UserId == currentUserId && m.LeftAt is null);
        var lastMessageDto = conversation.LastMessage is not null &&
                             (callerMember.ClearedAt is null || conversation.LastMessage.CreatedAt > callerMember.ClearedAt)
            ? MessagingMapping.ToMessageDto(conversation.LastMessage)
            : null;

        var (isBlockedByMe, isBlockedByPeer) = (false, false);
        if (conversation.Type == ConversationType.Direct)
        {
            var peerMember = conversation.Members.FirstOrDefault(m => m.UserId != currentUserId);
            if (peerMember is not null)
            {
                (isBlockedByMe, isBlockedByPeer) = await SocialLookup.GetBlockPairAsync(
                    _db, currentUserId, peerMember.UserId, cancellationToken);
            }
        }

        return OperationResult<ConversationDto>.Success(new ConversationDto(
            conversation.Id,
            conversation.Type.ToString(),
            conversation.Title,
            conversation.AvatarUrl,
            conversation.CreatedAt,
            conversation.LastMessageAt,
            members,
            lastMessageDto,
            MuteRules.IsMuted(callerMember.MutedUntil, DateTimeOffset.UtcNow),
            callerMember.MutedUntil,
            callerMember.PinnedAt is not null,
            callerMember.PinnedAt,
            callerMember.Category,
            callerMember.IsMarkedUnread,
            callerMember.IsHidden,
            isBlockedByMe,
            isBlockedByPeer));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetActiveConversationIdsAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default) =>
        await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.UserId == currentUserId && m.LeftAt == null)
            .Select(m => m.ConversationId)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsMemberAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default) =>
        _db.ConversationMembers
            .AsNoTracking()
            .AnyAsync(
                m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null,
                cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetCoMemberUserIdsAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default) =>
        await _db.ConversationMembers
            .AsNoTracking()
            .Where(m => m.UserId != currentUserId &&
                        m.LeftAt == null &&
                        _db.ConversationMembers.Any(mine =>
                            mine.ConversationId == m.ConversationId &&
                            mine.UserId == currentUserId &&
                            mine.LeftAt == null))
            .Select(m => m.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<ReadReceiptDto>> MarkReadAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var member = await _db.ConversationMembers
            .FirstOrDefaultAsync(
                m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null,
                cancellationToken);

        if (member is null)
        {
            return OperationResult<ReadReceiptDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        // Tin phải thuộc ĐÚNG hội thoại này — không tin id client gửi (AGENTS.md mục 9.2).
        var message = await _db.Messages
            .AsNoTracking()
            .Where(m => m.Id == messageId && m.ConversationId == conversationId)
            .Select(m => new { m.Id, m.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (message is null)
        {
            return OperationResult<ReadReceiptDto>.Failure(ErrorCodes.MessageNotFound);
        }

        var now = DateTimeOffset.UtcNow;

        // Mốc chỉ tiến: mở lại khung chat hoặc tab cũ gửi mốc cũ không phát lại sự kiện.
        if (!ConversationRules.CanAdvanceReadMarker(
                member.LastReadAt,
                member.LastReadMessageId,
                message.CreatedAt,
                message.Id))
        {
            if (member.IsMarkedUnread)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                     UPDATE conversation_members
                     SET is_marked_unread = FALSE
                     WHERE conversation_id = {conversationId} AND user_id = {currentUserId}
                     """,
                    cancellationToken);
                member.IsMarkedUnread = false;
            }

            return OperationResult<ReadReceiptDto>.Success(
                new ReadReceiptDto(
                    conversationId,
                    currentUserId,
                    member.LastReadMessageId ?? message.Id,
                    member.LastReadAt ?? now));
        }

        // Ghi mốc bằng MỘT câu lệnh có điều kiện tiến — hai tab gửi đồng thời cũng không làm
        // mốc bị lùi (điều kiện so sánh nằm ngay trong WHERE). Đồng thời xóa cờ đánh dấu chưa đọc thủ công.
        var updated = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             UPDATE conversation_members
             SET last_read_message_id = {message.Id}, last_read_at = {now}, is_marked_unread = FALSE
             WHERE conversation_id = {conversationId}
               AND user_id = {currentUserId}
               AND (last_read_at IS NULL
                    OR last_read_at < {message.CreatedAt}
                    OR (last_read_at = {message.CreatedAt} AND last_read_message_id < {message.Id}))
             """,
            cancellationToken);

        if (updated == 0)
        {
            // Tab khác đã ghi mốc mới hơn trong lúc này → trả lại mốc hiện tại, không phát trùng.
            var current = await _db.ConversationMembers
                .AsNoTracking()
                .FirstAsync(
                    m => m.ConversationId == conversationId && m.UserId == currentUserId,
                    cancellationToken);

            return OperationResult<ReadReceiptDto>.Success(
                new ReadReceiptDto(
                    conversationId,
                    currentUserId,
                    current.LastReadMessageId ?? message.Id,
                    current.LastReadAt ?? now));
        }

        var receipt = new ReadReceiptDto(conversationId, currentUserId, message.Id, now);

        // Câu lệnh trên cập nhật thẳng DB (không qua EF) → nạp lại entity đang bị track để
        // trong cùng request các chỗ đọc sau đó thấy đúng mốc mới.
        await _db.Entry(member).ReloadAsync(cancellationToken);

        // Nếu người dùng tắt thông báo đã xem, vẫn cập nhật mốc cho chính mình để xóa badge chưa đọc,
        // nhưng chỉ đồng bộ sự kiện sang các tab của chính mình (không gửi tới đối phương).
        var showReadReceipts = await _db.UserSettings
            .AsNoTracking()
            .Where(s => s.UserId == currentUserId)
            .Select(s => (bool?)s.ShowReadReceipts)
            .FirstOrDefaultAsync(cancellationToken) ?? true;

        var audienceUserIds = showReadReceipts
            ? await _db.ConversationMembers
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.LeftAt == null)
                .Select(m => m.UserId)
                .ToListAsync(cancellationToken)
            : [currentUserId];

        await _notifier.MessageReadAsync(conversationId, audienceUserIds, receipt, cancellationToken);

        return OperationResult<ReadReceiptDto>.Success(receipt);
    }

    /// <inheritdoc />
    public async Task<OperationResult<MuteStateDto>> MuteAsync(
        Guid currentUserId,
        Guid conversationId,
        MuteConversationRequest request,
        CancellationToken cancellationToken = default)
    {
        var member = await _db.ConversationMembers
            .FirstOrDefaultAsync(
                m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null,
                cancellationToken);

        if (member is null)
        {
            return OperationResult<MuteStateDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (!MuteRules.IsValidDuration(request.Duration))
        {
            return OperationResult<MuteStateDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var now = DateTimeOffset.UtcNow;
        member.MutedUntil = MuteRules.ResolveMutedUntil(request.Duration!, now);
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<MuteStateDto>.Success(
            new MuteStateDto(MuteRules.IsMuted(member.MutedUntil, now), member.MutedUntil));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationDto>> UpdateGroupAsync(
        Guid currentUserId,
        Guid conversationId,
        UpdateGroupConversationRequest request,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        if (conversation is null ||
            conversation.Members.All(m => m.UserId != currentUserId || m.LeftAt is not null))
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (conversation.Type != ConversationType.Group)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ValidationFailed);
        }

        if (request.Title is not null)
        {
            conversation.Title = request.Title.Trim();
        }

        if (request.AvatarUrl is not null)
        {
            conversation.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl)
                ? null
                : request.AvatarUrl.Trim();
        }

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyGroupKeySyncAsync(conversationId, conversation.Members.Where(m => m.LeftAt is null).Select(m => m.UserId).ToList(), needsRotation: false, cancellationToken);
        return await GetByIdAsync(currentUserId, conversationId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationDto>> AddGroupMembersAsync(
        Guid currentUserId,
        Guid conversationId,
        AddGroupMembersRequest request,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        if (conversation is null ||
            conversation.Members.All(m => m.UserId != currentUserId || m.LeftAt is not null))
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (conversation.Type != ConversationType.Group)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var activeIds = conversation.Members
            .Where(m => m.LeftAt is null)
            .Select(m => m.UserId)
            .ToHashSet();

        var newMemberIds = request.MemberIds
            .Distinct()
            .Where(id => !activeIds.Contains(id))
            .ToList();

        if (newMemberIds.Count == 0)
        {
            return await GetByIdAsync(currentUserId, conversationId, cancellationToken);
        }

        if (activeIds.Count + newMemberIds.Count > ConversationRules.MaxGroupMembers)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.MessagingGroupTooMany);
        }

        foreach (var memberId in newMemberIds)
        {
            if (!await AdminAccounts.IsActiveAndInteractableAsync(_db, currentUserId, memberId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.NotFound);
            }

            if (await SocialLookup.IsBlockedEitherWayAsync(_db, currentUserId, memberId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.MessagingUserBlocked);
            }

            if (!await SocialLookup.AreFriendsAsync(_db, currentUserId, memberId, cancellationToken))
            {
                return OperationResult<ConversationDto>.Failure(ErrorCodes.MessagingNotFriends);
            }
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var memberId in newMemberIds)
        {
            // Nếu người này từng ở trong nhóm (đã rời / bị xoá), kích hoạt lại dòng cũ để không trùng PK kép.
            var existing = conversation.Members.FirstOrDefault(m => m.UserId == memberId);
            if (existing is not null)
            {
                existing.LeftAt = null;
                existing.JoinedAt = now;
                existing.Role = MemberRole.Member;
            }
            else
            {
                conversation.Members.Add(new ConversationMember
                {
                    ConversationId = conversationId,
                    UserId = memberId,
                    Role = MemberRole.Member,
                    JoinedAt = now
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyGroupKeySyncAsync(conversationId, conversation.Members.Where(m => m.LeftAt is null).Select(m => m.UserId).ToList(), needsRotation: false, cancellationToken);
        return await GetByIdAsync(currentUserId, conversationId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationDto>> RemoveGroupMemberAsync(
        Guid currentUserId,
        Guid conversationId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        var caller = conversation?.Members.FirstOrDefault(m => m.UserId == currentUserId && m.LeftAt is null);
        if (conversation is null || caller is null)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (conversation.Type != ConversationType.Group)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ValidationFailed);
        }

        // Chỉ nhóm trưởng (Owner) mới được quyền xoá thành viên khác.
        if (caller.Role != MemberRole.Owner)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.Forbidden);
        }

        if (targetUserId == currentUserId)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var target = conversation.Members.FirstOrDefault(m => m.UserId == targetUserId && m.LeftAt is null);
        if (target is null)
        {
            return OperationResult<ConversationDto>.Failure(ErrorCodes.UserNotFound);
        }

        target.LeftAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        await NotifyGroupKeySyncAsync(conversationId, conversation.Members.Where(m => m.LeftAt is null).Select(m => m.UserId).ToList(), needsRotation: true, cancellationToken);
        return await GetByIdAsync(currentUserId, conversationId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> LeaveGroupAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _db.Conversations
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

        var caller = conversation?.Members.FirstOrDefault(m => m.UserId == currentUserId && m.LeftAt is null);
        if (conversation is null || caller is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (conversation.Type != ConversationType.Group)
        {
            return OperationResult<bool>.Failure(ErrorCodes.ValidationFailed);
        }

        caller.LeftAt = DateTimeOffset.UtcNow;

        // Nhóm trưởng rời nhóm → tự động chuyển quyền Owner cho thành viên vào sớm nhất còn ở lại.
        if (caller.Role == MemberRole.Owner)
        {
            var nextOwner = conversation.Members
                .Where(m => m.UserId != currentUserId && m.LeftAt is null)
                .OrderBy(m => m.JoinedAt)
                .FirstOrDefault();

            if (nextOwner is not null)
            {
                nextOwner.Role = MemberRole.Owner;
                caller.Role = MemberRole.Member;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyGroupKeySyncAsync(conversationId, conversation.Members.Where(m => m.LeftAt is null).Select(m => m.UserId).ToList(), needsRotation: true, cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    private async Task NotifyGroupKeySyncAsync(
        Guid conversationId,
        IReadOnlyList<Guid> activeMemberIds,
        bool needsRotation,
        CancellationToken cancellationToken)
    {
        if (activeMemberIds.Count == 0)
        {
            return;
        }

        var currentKeyVersion = await _db.ConversationE2eeKeys
            .AsNoTracking()
            .Where(k => k.ConversationId == conversationId)
            .Select(k => (int?)k.KeyVersion)
            .MaxAsync(cancellationToken) ?? 0;

        if (currentKeyVersion > 0)
        {
            await _notifier.ConversationKeyUpdatedAsync(
                conversationId,
                activeMemberIds,
                new ConversationKeyUpdatedDto(conversationId, currentKeyVersion, needsRotation),
                cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationPreferenceDto>> SetPinAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isPinned,
        CancellationToken cancellationToken = default)
    {
        var member = await GetActiveMemberForUpdateAsync(currentUserId, conversationId, cancellationToken);
        if (member is null)
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (!isPinned)
        {
            if (member.PinnedAt is not null)
            {
                member.PinnedAt = null;
                await _db.SaveChangesAsync(cancellationToken);
            }

            return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
        }

        if (member.PinnedAt is not null)
        {
            return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
        }

        var pinnedCount = await _db.ConversationMembers
            .CountAsync(
                m => m.UserId == currentUserId && m.LeftAt == null && m.PinnedAt != null && !m.IsHidden,
                cancellationToken);

        if (pinnedCount >= ConversationRules.MaxPinnedConversations)
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ConversationPinLimitReached);
        }

        member.PinnedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationPreferenceDto>> SetCategoryAsync(
        Guid currentUserId,
        Guid conversationId,
        string? category,
        CancellationToken cancellationToken = default)
    {
        if (!ConversationRules.IsValidCategory(category))
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ValidationFailed);
        }

        var member = await GetActiveMemberForUpdateAsync(currentUserId, conversationId, cancellationToken);
        if (member is null)
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        member.Category = category;
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationPreferenceDto>> SetUnreadAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isUnread,
        CancellationToken cancellationToken = default)
    {
        var member = await GetActiveMemberForUpdateAsync(currentUserId, conversationId, cancellationToken);
        if (member is null)
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        member.IsMarkedUnread = isUnread;
        await _db.SaveChangesAsync(cancellationToken);

        if (!isUnread)
        {
            var latestMessageId = await _db.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId)
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (latestMessageId is not null)
            {
                await MarkReadAsync(currentUserId, conversationId, latestMessageId.Value, cancellationToken);
            }
        }

        return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ConversationPreferenceDto>> SetHiddenAsync(
        Guid currentUserId,
        Guid conversationId,
        bool isHidden,
        string? pin,
        CancellationToken cancellationToken = default)
    {
        var member = await GetActiveMemberForUpdateAsync(currentUserId, conversationId, cancellationToken);
        if (member is null)
        {
            return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ConversationNotFound);
        }

        if (isHidden)
        {
            var settings = await _db.UserSettings
                .FirstOrDefaultAsync(s => s.UserId == currentUserId, cancellationToken);

            if (settings is null || string.IsNullOrEmpty(settings.HiddenChatPinHash))
            {
                if (string.IsNullOrEmpty(pin))
                {
                    return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.HiddenChatPinRequired);
                }

                if (!ConversationRules.IsValidHiddenPin(pin))
                {
                    return OperationResult<ConversationPreferenceDto>.Failure(ErrorCodes.ValidationFailed);
                }

                if (settings is null)
                {
                    settings = new UserSettings { UserId = currentUserId };
                    _db.UserSettings.Add(settings);
                }

                settings.HiddenChatPinHash = HiddenPinHasher.HashPassword(currentUserId.ToString("N"), pin);
                settings.UpdatedAt = DateTimeOffset.UtcNow;
            }

            member.IsHidden = true;
            // Bỏ ghim khi ẩn để không chiếm suất ghim ở danh sách chính.
            member.PinnedAt = null;
        }
        else
        {
            member.IsHidden = false;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<ConversationPreferenceDto>.Success(ToPreferenceDto(member));
    }

    /// <inheritdoc />
    public async Task<OperationResult<HiddenPinStatusDto>> GetHiddenStatusAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var hasPin = await _db.UserSettings
            .AsNoTracking()
            .AnyAsync(s => s.UserId == currentUserId && s.HiddenChatPinHash != null, cancellationToken);

        var hiddenCount = await _db.ConversationMembers
            .AsNoTracking()
            .CountAsync(m => m.UserId == currentUserId && m.LeftAt == null && m.IsHidden, cancellationToken);

        return OperationResult<HiddenPinStatusDto>.Success(new HiddenPinStatusDto(hasPin, hiddenCount));
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ConversationSummaryDto>>> GetHiddenConversationsAsync(
        Guid currentUserId,
        string pin,
        CancellationToken cancellationToken = default)
    {
        if (!ConversationRules.IsValidHiddenPin(pin))
        {
            return OperationResult<IReadOnlyList<ConversationSummaryDto>>.Failure(ErrorCodes.ValidationFailed);
        }

        var pinHash = await _db.UserSettings
            .AsNoTracking()
            .Where(s => s.UserId == currentUserId)
            .Select(s => s.HiddenChatPinHash)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrEmpty(pinHash))
        {
            return OperationResult<IReadOnlyList<ConversationSummaryDto>>.Failure(ErrorCodes.HiddenChatPinRequired);
        }

        var verifyResult = HiddenPinHasher.VerifyHashedPassword(currentUserId.ToString("N"), pinHash, pin);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            return OperationResult<IReadOnlyList<ConversationSummaryDto>>.Failure(ErrorCodes.HiddenChatPinInvalid);
        }

        var rows = await (
                from c in _db.Conversations.AsNoTracking()
                join m in _db.ConversationMembers.AsNoTracking()
                    on c.Id equals m.ConversationId
                where m.UserId == currentUserId
                      && m.LeftAt == null
                      && m.IsHidden
                      && (c.Type == ConversationType.Direct || c.Type == ConversationType.Group)
                orderby c.LastMessageAt ?? c.CreatedAt descending, c.Id descending
                select new ConversationListRow(
                    c.Id,
                    c.Type,
                    c.Title,
                    c.AvatarUrl,
                    c.LastMessageId,
                    c.LastMessageAt,
                    c.CreatedAt,
                    m.MutedUntil,
                    m.PinnedAt,
                    m.Category,
                    m.IsMarkedUnread,
                    m.IsHidden,
                    m.ClearedAt))
            .ToListAsync(cancellationToken);

        var summaries = await BuildSummariesAsync(currentUserId, rows, cancellationToken);
        return OperationResult<IReadOnlyList<ConversationSummaryDto>>.Success(summaries);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> ChangeHiddenPinAsync(
        Guid currentUserId,
        string currentPin,
        string newPin,
        CancellationToken cancellationToken = default)
    {
        if (!ConversationRules.IsValidHiddenPin(currentPin) || !ConversationRules.IsValidHiddenPin(newPin))
        {
            return OperationResult<bool>.Failure(ErrorCodes.ValidationFailed);
        }

        var settings = await _db.UserSettings
            .FirstOrDefaultAsync(s => s.UserId == currentUserId, cancellationToken);

        if (settings is null || string.IsNullOrEmpty(settings.HiddenChatPinHash))
        {
            return OperationResult<bool>.Failure(ErrorCodes.HiddenChatPinRequired);
        }

        var verifyResult = HiddenPinHasher.VerifyHashedPassword(
            currentUserId.ToString("N"),
            settings.HiddenChatPinHash,
            currentPin);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            return OperationResult<bool>.Failure(ErrorCodes.HiddenChatPinInvalid);
        }

        settings.HiddenChatPinHash = HiddenPinHasher.HashPassword(currentUserId.ToString("N"), newPin);
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return OperationResult<bool>.Success(true);
    }

    /// <inheritdoc />
    public async Task<OperationResult<bool>> DeleteForMeAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var member = await GetActiveMemberForUpdateAsync(currentUserId, conversationId, cancellationToken);
        if (member is null)
        {
            return OperationResult<bool>.Failure(ErrorCodes.ConversationNotFound);
        }

        var lastMessage = await _db.Conversations
            .AsNoTracking()
            .Where(c => c.Id == conversationId)
            .Select(c => new { c.LastMessageId, c.LastMessageAt })
            .FirstOrDefaultAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var clearedAt = lastMessage?.LastMessageAt is not null && lastMessage.LastMessageAt.Value > now
            ? lastMessage.LastMessageAt.Value
            : now;

        member.ClearedAt = clearedAt;
        member.PinnedAt = null;
        member.IsMarkedUnread = false;
        member.IsHidden = false;

        if (lastMessage?.LastMessageId is not null)
        {
            if (ConversationRules.CanAdvanceReadMarker(
                    member.LastReadAt,
                    member.LastReadMessageId,
                    clearedAt,
                    lastMessage.LastMessageId.Value))
            {
                member.LastReadMessageId = lastMessage.LastMessageId;
                member.LastReadAt = clearedAt;
            }
        }
        else if (member.LastReadAt is null || member.LastReadAt < clearedAt)
        {
            member.LastReadAt = clearedAt;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    private Task<ConversationMember?> GetActiveMemberForUpdateAsync(
        Guid currentUserId,
        Guid conversationId,
        CancellationToken cancellationToken) =>
        _db.ConversationMembers.FirstOrDefaultAsync(
            m => m.ConversationId == conversationId && m.UserId == currentUserId && m.LeftAt == null,
            cancellationToken);

    private static ConversationPreferenceDto ToPreferenceDto(ConversationMember member) =>
        new(
            member.ConversationId,
            member.PinnedAt is not null,
            member.PinnedAt,
            member.Category,
            member.IsMarkedUnread,
            member.IsHidden);

    /// <summary>Lỗi vi phạm ràng buộc duy nhất của PostgreSQL (SqlState 23505).</summary>
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private sealed record ConversationListRow(
        Guid Id,
        ConversationType Type,
        string? Title,
        string? AvatarUrl,
        Guid? LastMessageId,
        DateTimeOffset? LastMessageAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset? MutedUntil,
        DateTimeOffset? PinnedAt,
        string? Category,
        bool IsMarkedUnread,
        bool IsHidden,
        DateTimeOffset? ClearedAt);
}
