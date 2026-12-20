String? _cleanNullable(Object? value) {
  if (value == null) {
    return null;
  }
  final text = value.toString().trim();
  return text.isEmpty ? null : text;
}

/// Người dùng trong hội thoại.
class ConversationPeer {
  const ConversationPeer({
    required this.userId,
    required this.displayName,
    this.userName,
    this.avatarUrl,
    this.isOnline = false,
    this.lastSeenAt,
    this.lastReadMessageId,
    this.lastReadAt,
    this.role = 'Member',
  });

  final String userId;
  final String displayName;
  final String? userName;
  final String? avatarUrl;

  /// Trạng thái online (NC GĐ 7) — chỉ đúng cho người cùng hội thoại.
  final bool isOnline;

  /// Lần cuối online (chỉ khi đang offline và đã từng kết nối).
  final DateTime? lastSeenAt;

  /// Mốc đã đọc của riêng người này (dùng hiện "Đã đọc"/"Đã xem bởi N").
  final String? lastReadMessageId;
  final DateTime? lastReadAt;

  /// Vai trò trong hội thoại: `'Owner'` (nhóm trưởng) hoặc `'Member'`.
  final String role;

  bool get isOwner => role == 'Owner';

  factory ConversationPeer.fromJson(Map<String, dynamic> json) => ConversationPeer(
        userId: (json['userId'] ?? json['id'] ?? '').toString(),
        displayName: (json['displayName'] ?? '').toString(),
        userName: _nullable(json['userName']),
        avatarUrl: _cleanNullable(json['avatarUrl']),
        isOnline: json['isOnline'] == true,
        lastSeenAt: _dateTime(json['lastSeenAt']),
        lastReadMessageId: _nullable(json['lastReadMessageId']),
        lastReadAt: _dateTime(json['lastReadAt']),
        role: (json['role'] ?? 'Member').toString(),
      );

  static String? _nullable(dynamic value) {
    final text = value?.toString().trim();
    return (text == null || text.isEmpty) ? null : text;
  }

  static DateTime? _dateTime(dynamic value) {
    final text = value?.toString();
    if (text == null || text.isEmpty) {
      return null;
    }
    return DateTime.tryParse(text)?.toLocal();
  }
}

class LastMessagePreview {
  const LastMessagePreview({
    required this.id,
    required this.senderId,
    required this.preview,
    required this.type,
    required this.createdAt,
    this.isDeleted = false,
    this.isEncrypted = false,
  });

  final String id;
  final String senderId;
  final String preview;
  final String type;
  final DateTime createdAt;
  final bool isDeleted;
  final bool isEncrypted;

  factory LastMessagePreview.fromJson(Map<String, dynamic> json) => LastMessagePreview(
        id: (json['id'] ?? '').toString(),
        senderId: (json['senderId'] ?? '').toString(),
        preview: (json['preview'] ?? '').toString(),
        type: (json['type'] ?? 'Text').toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
        isDeleted: json['isDeleted'] == true,
        isEncrypted: json['isEncrypted'] == true,
      );
}

/// Trạng thái mã PIN ẩn hội thoại và số lượng hội thoại đang ẩn của tôi.
class HiddenPinStatus {
  const HiddenPinStatus({
    required this.hasPin,
    required this.hiddenCount,
  });

  final bool hasPin;
  final int hiddenCount;

  factory HiddenPinStatus.fromJson(Map<String, dynamic> json) => HiddenPinStatus(
        hasPin: json['hasPin'] == true,
        hiddenCount: json['hiddenCount'] is int
            ? json['hiddenCount'] as int
            : int.tryParse(json['hiddenCount']?.toString() ?? '') ?? 0,
      );
}

/// Một dòng trong danh sách hội thoại.
class ConversationSummary {
  const ConversationSummary({
    required this.id,
    required this.type,
    required this.memberCount,
    required this.unreadCount,
    this.title,
    this.groupAvatarUrl,
    this.peer,
    this.lastMessage,
    this.lastMessageAt,
    this.isMuted = false,
    this.mutedUntil,
    this.isHidden = false,
    this.isPinned = false,
    this.pinnedAt,
    this.category,
    this.isMarkedUnread = false,
    this.isBlockedByMe = false,
    this.isBlockedByPeer = false,
  });

  final String id;
  final String type;
  final String? title;
  final String? groupAvatarUrl;
  final ConversationPeer? peer;
  final LastMessagePreview? lastMessage;
  final int unreadCount;
  final int memberCount;
  final DateTime? lastMessageAt;

  /// Trạng thái tắt thông báo của chính tôi (NC Ưu tiên 2).
  final bool isMuted;
  final DateTime? mutedUntil;

  /// Hội thoại được ẩn bằng mã PIN ở phía người dùng hiện tại.
  final bool isHidden;

  /// Các tùy chọn hội thoại cá nhân hóa của tôi.
  final bool isPinned;
  final DateTime? pinnedAt;
  final String? category;
  final bool isMarkedUnread;

  /// Trạng thái chặn giữa hai người (chỉ áp dụng cho hội thoại 1–1).
  final bool isBlockedByMe;
  final bool isBlockedByPeer;

  bool get isGroup => type == 'Group';
  bool get hasUnread => unreadCount > 0 || isMarkedUnread;
  bool get isBlocked => isBlockedByMe || isBlockedByPeer;
  String get displayTitle => isGroup ? (title ?? '') : (peer?.displayName ?? '');
  String? get avatarUrl => isGroup ? groupAvatarUrl : peer?.avatarUrl;

  factory ConversationSummary.fromJson(Map<String, dynamic> json) => ConversationSummary(
        id: (json['id'] ?? '').toString(),
        type: (json['type'] ?? 'Direct').toString(),
        title: json['title']?.toString(),
        groupAvatarUrl: _cleanNullable(json['avatarUrl']),
        peer: json['peer'] is Map
            ? ConversationPeer.fromJson((json['peer'] as Map).cast<String, dynamic>())
            : null,
        lastMessage: json['lastMessage'] is Map
            ? LastMessagePreview.fromJson((json['lastMessage'] as Map).cast<String, dynamic>())
            : null,
        unreadCount: _intValue(json['unreadCount']),
        memberCount: _intValue(json['memberCount']),
        lastMessageAt:
            DateTime.tryParse((json['lastMessageAt'] ?? '').toString())?.toLocal(),
        isMuted: json['isMuted'] == true,
        mutedUntil: _parseDate(json['mutedUntil']),
        isHidden: json['isHidden'] == true,
        isPinned: json['isPinned'] == true,
        pinnedAt: _parseDate(json['pinnedAt']),
        category: _cleanNullable(json['category']),
        isMarkedUnread: json['isMarkedUnread'] == true,
        isBlockedByMe: json['isBlockedByMe'] == true,
        isBlockedByPeer: json['isBlockedByPeer'] == true,
      );

  static int _intValue(dynamic value) =>
      value is int ? value : int.tryParse(value?.toString() ?? '') ?? 0;
}

/// Chi tiết hội thoại (`GET /api/conversations/{id}`), dùng để hiện tên nhóm/thành viên.
class ConversationDetail {
  const ConversationDetail({
    required this.id,
    required this.type,
    required this.members,
    this.title,
    this.avatarUrl,
    this.isMuted = false,
    this.mutedUntil,
    this.isHidden = false,
    this.isPinned = false,
    this.pinnedAt,
    this.category,
    this.isMarkedUnread = false,
    this.isBlockedByMe = false,
    this.isBlockedByPeer = false,
  });

  final String id;
  final String type;
  final String? title;
  final String? avatarUrl;
  final List<ConversationPeer> members;
  final bool isMuted;
  final DateTime? mutedUntil;
  final bool isHidden;
  final bool isPinned;
  final DateTime? pinnedAt;
  final String? category;
  final bool isMarkedUnread;
  final bool isBlockedByMe;
  final bool isBlockedByPeer;

  bool get isGroup => type == 'Group';
  bool get isBlocked => isBlockedByMe || isBlockedByPeer;

  String displayTitle(String currentUserId) {
    if (isGroup) {
      return title ?? '';
    }
    for (final member in members) {
      if (member.userId != currentUserId) {
        return member.displayName;
      }
    }
    return '';
  }

  factory ConversationDetail.fromJson(Map<String, dynamic> json) => ConversationDetail(
        id: (json['id'] ?? '').toString(),
        type: (json['type'] ?? 'Direct').toString(),
        title: json['title']?.toString(),
        avatarUrl: _cleanNullable(json['avatarUrl']),
        members: (json['members'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => ConversationPeer.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        isMuted: json['isMuted'] == true,
        mutedUntil: _parseDate(json['mutedUntil']),
        isHidden: json['isHidden'] == true,
        isPinned: json['isPinned'] == true,
        pinnedAt: _parseDate(json['pinnedAt']),
        category: _cleanNullable(json['category']),
        isMarkedUnread: json['isMarkedUnread'] == true,
        isBlockedByMe: json['isBlockedByMe'] == true,
        isBlockedByPeer: json['isBlockedByPeer'] == true,
      );
}

class MessageAttachment {
  const MessageAttachment({
    required this.url,
    this.mediaId,
    this.thumbnailUrl,
    this.width,
    this.height,
    this.resourceType = 'Image',
    this.mimeType,
    this.originalFilename,
    this.sizeBytes = 0,
    this.durationSeconds,
    this.isEncrypted = false,
  });

  final String url;
  final String? mediaId;
  final String? thumbnailUrl;
  final int? width;
  final int? height;
  final String resourceType;
  final String? mimeType;
  final String? originalFilename;
  final int sizeBytes;
  final double? durationSeconds;
  final bool isEncrypted;

  bool get isVideo => resourceType == 'Video';
  bool get isFile => resourceType == 'File';
  bool get isImage => !isVideo && !isFile;

  factory MessageAttachment.fromJson(Map<String, dynamic> json) => MessageAttachment(
        url: (json['url'] ?? '').toString(),
        mediaId: _cleanNullable(json['mediaId']),
        thumbnailUrl: _cleanNullable(json['thumbnailUrl']),
        width: json['width'] is int ? json['width'] as int : null,
        height: json['height'] is int ? json['height'] as int : null,
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: _cleanNullable(json['mimeType']),
        originalFilename: _cleanNullable(json['originalFilename']),
        sizeBytes: json['sizeBytes'] is int
            ? json['sizeBytes'] as int
            : int.tryParse(json['sizeBytes']?.toString() ?? '') ?? 0,
        durationSeconds: json['durationSeconds'] is num
            ? (json['durationSeconds'] as num).toDouble()
            : double.tryParse(json['durationSeconds']?.toString() ?? ''),
        isEncrypted: json['isEncrypted'] == true,
      );
}

/// Ảnh chụp tin được phản hồi (NC Ưu tiên 2).
class MessageQuote {
  const MessageQuote({
    required this.messageId,
    required this.senderId,
    required this.senderDisplayName,
    required this.type,
    required this.isDeleted,
    this.contentPreview,
    this.isEncrypted = false,
  });

  final String messageId;
  final String senderId;
  final String senderDisplayName;
  final String? contentPreview;
  final String type;
  final bool isDeleted;
  final bool isEncrypted;

  factory MessageQuote.fromJson(Map<String, dynamic> json) => MessageQuote(
        messageId: (json['messageId'] ?? '').toString(),
        senderId: (json['senderId'] ?? '').toString(),
        senderDisplayName: (json['senderDisplayName'] ?? '').toString(),
        contentPreview: (json['contentPreview']?.toString().isEmpty ?? true)
            ? null
            : json['contentPreview'].toString(),
        type: (json['type'] ?? 'Text').toString(),
        isDeleted: json['isDeleted'] == true,
        isEncrypted: json['isEncrypted'] == true,
      );
}

/// Nguồn của tin chuyển tiếp (NC Ưu tiên 2).
class ForwardedFrom {
  const ForwardedFrom({
    required this.messageId,
    required this.senderId,
    required this.senderDisplayName,
  });

  final String messageId;
  final String senderId;
  final String senderDisplayName;

  factory ForwardedFrom.fromJson(Map<String, dynamic> json) => ForwardedFrom(
        messageId: (json['messageId'] ?? '').toString(),
        senderId: (json['senderId'] ?? '').toString(),
        senderDisplayName: (json['senderDisplayName'] ?? '').toString(),
      );
}

/// Một loại cảm xúc đang có trên tin (NC Ưu tiên 2).
class ChatReaction {
  const ChatReaction({
    required this.reaction,
    required this.emoji,
    required this.count,
    required this.reactedByMe,
  });

  final String reaction;
  final String emoji;
  final int count;
  final bool reactedByMe;

  factory ChatReaction.fromJson(Map<String, dynamic> json) => ChatReaction(
        reaction: (json['reaction'] ?? '').toString(),
        emoji: (json['emoji'] ?? '').toString(),
        count: json['count'] is int ? json['count'] as int : 0,
        reactedByMe: json['reactedByMe'] == true,
      );
}

/// Tin nhắn trong khung chat.
class ChatMessage {
  const ChatMessage({
    required this.id,
    required this.conversationId,
    required this.senderId,
    required this.type,
    required this.attachments,
    required this.clientMessageId,
    required this.createdAt,
    this.content,
    this.replyTo,
    this.forwardedFrom,
    this.editedAt,
    this.deletedAt,
    this.reactions = const [],
    this.isEncrypted = false,
    this.callId,
  });

  final String id;
  final String conversationId;
  final String senderId;
  final String type;
  final String? content;
  final List<MessageAttachment> attachments;
  final String clientMessageId;
  final DateTime createdAt;
  final MessageQuote? replyTo;
  final ForwardedFrom? forwardedFrom;
  final DateTime? editedAt;

  /// Khác null = tin đã bị thu hồi; nội dung/tệp/cảm xúc đã rỗng.
  final DateTime? deletedAt;
  final List<ChatReaction> reactions;
  final bool isEncrypted;
  final String? callId;

  bool get isDeleted => deletedAt != null;

  factory ChatMessage.fromJson(Map<String, dynamic> json) => ChatMessage(
        id: (json['id'] ?? '').toString(),
        conversationId: (json['conversationId'] ?? '').toString(),
        senderId: (json['senderId'] ?? '').toString(),
        type: (json['type'] ?? 'Text').toString(),
        content: (json['content']?.toString().trim().isEmpty ?? true)
            ? null
            : json['content'].toString(),
        attachments: (json['attachments'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => MessageAttachment.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        clientMessageId: (json['clientMessageId'] ?? '').toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
        replyTo: json['replyTo'] is Map
            ? MessageQuote.fromJson((json['replyTo'] as Map).cast<String, dynamic>())
            : null,
        forwardedFrom: json['forwardedFrom'] is Map
            ? ForwardedFrom.fromJson((json['forwardedFrom'] as Map).cast<String, dynamic>())
            : null,
        editedAt: _parseDate(json['editedAt']),
        deletedAt: _parseDate(json['deletedAt']),
        reactions: (json['reactions'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => ChatReaction.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        isEncrypted: json['isEncrypted'] == true,
        callId: json['callId']?.toString(),
      );
}

DateTime? _parseDate(dynamic value) {
  final text = value?.toString();
  if (text == null || text.isEmpty) {
    return null;
  }
  return DateTime.tryParse(text)?.toLocal();
}

/// Một tin đang được ghim trong hội thoại.
class PinnedMessage {
  const PinnedMessage({
    required this.message,
    required this.pinnedByUserId,
    required this.pinnedByDisplayName,
    required this.pinnedAt,
  });

  final ChatMessage message;
  final String pinnedByUserId;
  final String pinnedByDisplayName;
  final DateTime pinnedAt;

  factory PinnedMessage.fromJson(Map<String, dynamic> json) => PinnedMessage(
        message: ChatMessage.fromJson(
          (json['message'] as Map).cast<String, dynamic>(),
        ),
        pinnedByUserId: (json['pinnedByUserId'] ?? '').toString(),
        pinnedByDisplayName: (json['pinnedByDisplayName'] ?? '').toString(),
        pinnedAt: _parseDate(json['pinnedAt']) ?? DateTime.now(),
      );
}

/// Danh sách ghim hiện tại của hội thoại.
class PinnedMessages {
  const PinnedMessages({required this.conversationId, required this.pinned});

  final String conversationId;
  final List<PinnedMessage> pinned;

  factory PinnedMessages.fromJson(Map<String, dynamic> json) => PinnedMessages(
        conversationId: (json['conversationId'] ?? '').toString(),
        pinned: (json['pinned'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => PinnedMessage.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
      );
}

/// Một kết quả tìm kiếm tin nhắn.
class MessageSearchResult {
  const MessageSearchResult({
    required this.messageId,
    required this.conversationId,
    required this.conversationType,
    required this.senderId,
    required this.senderDisplayName,
    required this.createdAt,
    this.conversationTitle,
    this.peerDisplayName,
    this.contentPreview,
  });

  final String messageId;
  final String conversationId;
  final String conversationType;
  final String? conversationTitle;
  final String? peerDisplayName;
  final String senderId;
  final String senderDisplayName;
  final String? contentPreview;
  final DateTime createdAt;

  String get conversationLabel =>
      conversationTitle ?? peerDisplayName ?? senderDisplayName;

  factory MessageSearchResult.fromJson(Map<String, dynamic> json) => MessageSearchResult(
        messageId: (json['messageId'] ?? '').toString(),
        conversationId: (json['conversationId'] ?? '').toString(),
        conversationType: (json['conversationType'] ?? 'Direct').toString(),
        conversationTitle: (json['conversationTitle']?.toString().isEmpty ?? true)
            ? null
            : json['conversationTitle'].toString(),
        peerDisplayName: (json['peerDisplayName']?.toString().isEmpty ?? true)
            ? null
            : json['peerDisplayName'].toString(),
        senderId: (json['senderId'] ?? '').toString(),
        senderDisplayName: (json['senderDisplayName'] ?? '').toString(),
        contentPreview: (json['contentPreview']?.toString().isEmpty ?? true)
            ? null
            : json['contentPreview'].toString(),
        createdAt: _parseDate(json['createdAt']) ?? DateTime.now(),
      );
}

/// Một trang lịch sử chat: tin theo thứ tự cũ → mới + con trỏ tải trang cũ hơn.
class ChatHistory {
  const ChatHistory({
    required this.messages,
    required this.nextCursor,
    required this.hasMore,
  });

  final List<ChatMessage> messages;
  final String? nextCursor;
  final bool hasMore;
}

