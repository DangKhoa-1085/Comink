import 'package:flutter_test/flutter_test.dart';

import 'package:comink_mobile/features/chats/domain/chat_models.dart';

void main() {
  test('ChatMessage parses quote, reactions and edited state', () {
    final message = ChatMessage.fromJson({
      'id': 'm1',
      'conversationId': 'c1',
      'senderId': 'u1',
      'type': 'Text',
      'content': 'đã sửa',
      'attachments': const [],
      'clientMessageId': 'client-1',
      'createdAt': '2026-11-20T10:00:00Z',
      'editedAt': '2026-11-20T10:05:00Z',
      'replyTo': {
        'messageId': 'm0',
        'senderId': 'u2',
        'senderDisplayName': 'Bob',
        'contentPreview': 'tin gốc',
        'type': 'Text',
        'isDeleted': false,
      },
      'reactions': [
        {'reaction': 'love', 'emoji': '❤️', 'count': 2, 'reactedByMe': true},
      ],
    });

    expect(message.isDeleted, isFalse);
    expect(message.editedAt, isNotNull);
    expect(message.replyTo?.messageId, 'm0');
    expect(message.replyTo?.senderDisplayName, 'Bob');
    expect(message.reactions.single.reaction, 'love');
    expect(message.reactions.single.count, 2);
    expect(message.reactions.single.reactedByMe, isTrue);
  });

  test('ChatMessage hides content of recalled message', () {
    final message = ChatMessage.fromJson({
      'id': 'm2',
      'conversationId': 'c1',
      'senderId': 'u1',
      'type': 'Text',
      'content': null,
      'attachments': const [],
      'clientMessageId': 'client-2',
      'createdAt': '2026-11-20T10:00:00Z',
      'deletedAt': '2026-11-20T10:10:00Z',
      'replyTo': null,
      'reactions': const [],
    });

    expect(message.isDeleted, isTrue);
    expect(message.content, isNull);
    expect(message.reactions, isEmpty);
  });

  test('ConversationSummary parses mute and deleted preview', () {
    final summary = ConversationSummary.fromJson({
      'id': 'c1',
      'type': 'Direct',
      'title': null,
      'memberCount': 2,
      'unreadCount': 3,
      'isMuted': true,
      'mutedUntil': '2026-11-20T11:00:00Z',
      'peer': {'userId': 'u2', 'displayName': 'Bob', 'isOnline': false},
      'lastMessage': {
        'id': 'm1',
        'senderId': 'u2',
        'preview': '',
        'type': 'Text',
        'createdAt': '2026-11-20T10:00:00Z',
        'isDeleted': true,
      },
    });

    expect(summary.isMuted, isTrue);
    expect(summary.mutedUntil, isNotNull);
    expect(summary.lastMessage?.isDeleted, isTrue);
  });

  test('PinnedMessages and MessageSearchResult parse API payloads', () {
    final pinned = PinnedMessages.fromJson({
      'conversationId': 'c1',
      'pinned': [
        {
          'message': {
            'id': 'm1',
            'conversationId': 'c1',
            'senderId': 'u1',
            'type': 'Text',
            'content': 'tin ghim',
            'attachments': const [],
            'clientMessageId': 'client-1',
            'createdAt': '2026-11-20T10:00:00Z',
            'reactions': const [],
          },
          'pinnedByUserId': 'u2',
          'pinnedByDisplayName': 'Bob',
          'pinnedAt': '2026-11-20T10:05:00Z',
        },
      ],
    });
    expect(pinned.pinned.single.pinnedByDisplayName, 'Bob');

    final result = MessageSearchResult.fromJson({
      'messageId': 'm1',
      'conversationId': 'c1',
      'conversationTitle': null,
      'conversationType': 'Direct',
      'peerDisplayName': 'Bob',
      'senderId': 'u1',
      'senderDisplayName': 'Alice',
      'contentPreview': 'Cuộc họp nhóm',
      'createdAt': '2026-11-20T10:00:00Z',
    });
    expect(result.conversationLabel, 'Bob');
    expect(result.contentPreview, 'Cuộc họp nhóm');
  });

  test('ConversationPeer parses Owner role and defaults to Member', () {
    final owner = ConversationPeer.fromJson({
      'userId': 'u1',
      'displayName': 'Alice',
      'userName': 'alice',
      'avatarUrl': 'https://cdn.example.com/a.jpg',
      'role': 'Owner',
    });
    final member = ConversationPeer.fromJson({
      'userId': 'u2',
      'displayName': 'Bob',
      'avatarUrl': '  ',
    });

    expect(owner.role, 'Owner');
    expect(owner.isOwner, isTrue);
    expect(owner.avatarUrl, 'https://cdn.example.com/a.jpg');
    expect(member.role, 'Member');
    expect(member.isOwner, isFalse);
    expect(member.avatarUrl, isNull);
  });

  test('ConversationSummary and ConversationDetail parse group avatarUrl and roles', () {
    final summary = ConversationSummary.fromJson({
      'id': 'g1',
      'type': 'Group',
      'title': 'Nhóm đồ án',
      'avatarUrl': 'https://cdn.example.com/group.png',
      'memberCount': 3,
      'unreadCount': 0,
    });
    final summaryEmptyAvatar = ConversationSummary.fromJson({
      'id': 'g2',
      'type': 'Group',
      'title': 'Nhóm 2',
      'avatarUrl': '',
      'memberCount': 3,
      'unreadCount': 0,
    });
    final detail = ConversationDetail.fromJson({
      'id': 'g1',
      'type': 'Group',
      'title': 'Nhóm đồ án',
      'avatarUrl': 'https://cdn.example.com/group.png',
      'members': [
        {'userId': 'u1', 'displayName': 'Alice', 'role': 'Owner'},
        {'userId': 'u2', 'displayName': 'Bob', 'role': 'Member'},
      ],
    });

    expect(summary.isGroup, isTrue);
    expect(summary.avatarUrl, 'https://cdn.example.com/group.png');
    expect(summaryEmptyAvatar.avatarUrl, isNull);
    expect(detail.avatarUrl, 'https://cdn.example.com/group.png');
    expect(detail.members.first.isOwner, isTrue);
    expect(detail.members.last.isOwner, isFalse);
  });

  test('ConversationSummary and ConversationDetail parse isHidden flag', () {
    final hiddenSummary = ConversationSummary.fromJson({
      'id': 'c-hidden',
      'type': 'Direct',
      'memberCount': 2,
      'unreadCount': 1,
      'isHidden': true,
    });
    final visibleDetail = ConversationDetail.fromJson({
      'id': 'c-visible',
      'type': 'Direct',
      'members': const [],
    });
    final hiddenDetail = ConversationDetail.fromJson({
      'id': 'c-hidden',
      'type': 'Direct',
      'members': const [],
      'isHidden': true,
    });

    expect(hiddenSummary.isHidden, isTrue);
    expect(visibleDetail.isHidden, isFalse);
    expect(hiddenDetail.isHidden, isTrue);
  });

  test('ConversationSummary, ConversationDetail and HiddenPinStatus parse actions & block flags',
      () {
    final summary = ConversationSummary.fromJson({
      'id': 'c-pinned',
      'type': 'Direct',
      'memberCount': 2,
      'unreadCount': 0,
      'isPinned': true,
      'pinnedAt': '2026-12-01T10:00:00Z',
      'category': 'CloseFriends',
      'isMarkedUnread': true,
      'isBlockedByMe': true,
    });
    final detail = ConversationDetail.fromJson({
      'id': 'c-blocked',
      'type': 'Direct',
      'members': const [],
      'isBlockedByPeer': true,
      'category': 'Work',
    });
    final pinStatus = HiddenPinStatus.fromJson({
      'hasPin': true,
      'hiddenCount': 2,
    });

    expect(summary.isPinned, isTrue);
    expect(summary.pinnedAt, isNotNull);
    expect(summary.category, 'CloseFriends');
    expect(summary.isMarkedUnread, isTrue);
    expect(summary.hasUnread, isTrue);
    expect(summary.isBlocked, isTrue);

    expect(detail.isBlockedByPeer, isTrue);
    expect(detail.isBlocked, isTrue);
    expect(detail.category, 'Work');

    expect(pinStatus.hasPin, isTrue);
    expect(pinStatus.hiddenCount, 2);
  });
}
