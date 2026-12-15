import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/i18n/locale_controller.dart';
import '../../../core/network/providers.dart';
import '../../../core/notifications/message_alert_settings.dart';
import '../../../core/notifications/message_alert_sound.dart';
import '../../../core/widgets/app_avatar.dart';
import '../../../router/app_router.dart';
import '../../auth/data/session_controller.dart';
import '../../chats/data/chat_providers.dart';
import '../../chats/data/chat_realtime.dart';
import '../../chats/data/e2ee_crypto.dart';
import '../../chats/data/e2ee_manager.dart';
import '../../chats/domain/chat_models.dart';

/// Dữ liệu hiển thị trên thẻ thông báo tin nhắn nổi ở đầu màn hình.
class _IncomingMessageAlert {
  const _IncomingMessageAlert({
    required this.messageId,
    required this.conversationId,
    required this.senderName,
    required this.preview,
    this.senderAvatarUrl,
    this.groupTitle,
  });

  final String messageId;
  final String conversationId;
  final String senderName;
  final String? senderAvatarUrl;
  final String? groupTitle;
  final String preview;
}

/// Lớp phủ toàn cục hiển thị banner thông báo khi có tin nhắn mới đến qua SignalR.
/// Tự động bỏ qua tin của chính mình, cuộc trò chuyện đang mở, hội thoại tắt chuông hoặc ẩn bằng PIN.
class MessageAlertOverlay extends ConsumerStatefulWidget {
  const MessageAlertOverlay({super.key, required this.child});

  final Widget child;

  @override
  ConsumerState<MessageAlertOverlay> createState() => _MessageAlertOverlayState();
}

class _MessageAlertOverlayState extends ConsumerState<MessageAlertOverlay> {
  static const Duration _autoDismissDuration = Duration(milliseconds: 4500);

  StreamSubscription<Map<String, dynamic>>? _subscription;
  Timer? _dismissTimer;
  _IncomingMessageAlert? _activeAlert;
  String? _lastMessageId;

  @override
  void initState() {
    super.initState();
    _subscription = ref.read(chatRealtimeProvider).messageEvents.listen(_onMessagePayload);
  }

  @override
  void dispose() {
    _dismissTimer?.cancel();
    unawaited(_subscription?.cancel());
    super.dispose();
  }

  void _dismiss() {
    _dismissTimer?.cancel();
    _dismissTimer = null;
    if (_activeAlert != null && mounted) {
      setState(() => _activeAlert = null);
    }
  }

  Future<void> _onMessagePayload(Map<String, dynamic> data) async {
    if (!ref.read(messageAlertSettingsProvider)) {
      return;
    }

    final currentUserId = ref.read(sessionControllerProvider).user?.id;
    if (currentUserId == null || currentUserId.isEmpty) {
      return;
    }

    final message = ChatMessage.fromJson(data);
    if (message.conversationId.isEmpty ||
        message.senderId == currentUserId ||
        message.type == 'System' ||
        message.isDeleted) {
      return;
    }

    if (message.id.isNotEmpty && message.id == _lastMessageId) {
      return;
    }

    final currentPath =
        ref.read(routerProvider).routerDelegate.currentConfiguration.uri.path;
    final targetPath = '/chats/${message.conversationId}';
    if (currentPath == targetPath) {
      return;
    }

    final cachedList = ref.read(conversationsProvider).maybeWhen(
          data: (items) => items,
          orElse: () => null,
        );
    ConversationSummary? summary;
    if (cachedList != null) {
      for (final item in cachedList) {
        if (item.id == message.conversationId) {
          summary = item;
          break;
        }
      }
    }

    if (summary != null && (summary.isHidden || summary.isMuted)) {
      return;
    }

    ConversationDetail? detail =
        ref.read(conversationDetailProvider(message.conversationId)).maybeWhen(
              data: (value) => value,
              orElse: () => null,
            );
    if (detail != null && (detail.isHidden || detail.isMuted)) {
      return;
    }

    // `GET /api/conversations` không trả hội thoại đã ẩn; nếu không thấy trong danh sách
    // thì luôn kiểm tra chi tiết để chặn tuyệt đối việc báo tin từ hộp thoại ẩn bằng PIN.
    final needsDetailFetch = summary == null || (summary.isGroup && detail == null);
    if (needsDetailFetch) {
      try {
        final raw = await ref
            .read(apiClientProvider)
            .get('/api/conversations/${message.conversationId}');
        if (raw is! Map) {
          return;
        }
        detail = ConversationDetail.fromJson(raw.cast<String, dynamic>());
      } catch (_) {
        return;
      }
    }

    if (!mounted || !ref.read(messageAlertSettingsProvider)) {
      return;
    }

    if (detail != null && (detail.isHidden || detail.isMuted)) {
      return;
    }

    final latestPath =
        ref.read(routerProvider).routerDelegate.currentConfiguration.uri.path;
    if (latestPath == targetPath) {
      return;
    }

    final l10n = AppLocalizations(ref.read(localeControllerProvider));
    ConversationPeer? senderMember;
    if (detail != null) {
      for (final member in detail.members) {
        if (member.userId == message.senderId) {
          senderMember = member;
          break;
        }
      }
    }

    final senderName =
        senderMember?.displayName ?? summary?.peer?.displayName ?? l10n.t('chat_alert_new_message');
    final senderAvatarUrl = senderMember?.avatarUrl ?? summary?.peer?.avatarUrl;
    final isGroup = detail?.isGroup ?? summary?.isGroup ?? false;
    final rawGroupTitle = detail?.title ?? summary?.title;
    final groupTitle =
        (isGroup && rawGroupTitle != null && rawGroupTitle.trim().isNotEmpty)
            ? rawGroupTitle.trim()
            : null;
    final preview = await _formatPreview(message, l10n);

    if (!mounted || !ref.read(messageAlertSettingsProvider)) {
      return;
    }

    _lastMessageId = message.id;
    _dismissTimer?.cancel();
    _dismissTimer = Timer(_autoDismissDuration, _dismiss);

    unawaited(HapticFeedback.lightImpact());
    unawaited(playMessageAlertSound());
    setState(() {
      _activeAlert = _IncomingMessageAlert(
        messageId: message.id,
        conversationId: message.conversationId,
        senderName: senderName,
        senderAvatarUrl: senderAvatarUrl,
        groupTitle: groupTitle,
        preview: preview,
      );
    });
  }

  Future<String> _formatPreview(ChatMessage message, AppLocalizations l10n) async {
    if (message.type == 'Call') {
      return l10n.t('chat_alert_call');
    }
    final isE2ee = message.isEncrypted || E2eeCrypto.parseE2eeEnvelope(message.content) != null;
    if (isE2ee) {
      final dec = await ref
          .read(e2eeControllerProvider.notifier)
          .decryptMessageContent(message.conversationId, message.content, isEncryptedHint: true);
      if (dec.failed) {
        return l10n.t('e2ee_encrypted_preview');
      }
      final decryptedText = dec.text.trim();
      if (decryptedText.isNotEmpty) {
        return decryptedText;
      }
      if (dec.attachments.isNotEmpty || message.attachments.isNotEmpty) {
        return l10n.t('chat_alert_media');
      }
      return l10n.t('e2ee_encrypted_preview');
    }
    final content = message.content?.trim();
    if (content != null && content.isNotEmpty) {
      return content;
    }
    if (message.attachments.isNotEmpty) {
      return l10n.t('chat_alert_media');
    }
    return l10n.t('chat_alert_new_message');
  }

  void _openConversation(_IncomingMessageAlert alert) {
    _dismiss();
    ref.read(routerProvider).go('/chats/${alert.conversationId}');
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<bool>(messageAlertSettingsProvider, (previous, enabled) {
      if (!enabled) {
        _dismiss();
      }
    });

    ref.listen<SessionState>(sessionControllerProvider, (previous, next) {
      if (!next.isAuthenticated) {
        _lastMessageId = null;
        _dismiss();
      }
    });

    final alert = _activeAlert;
    final colors = Theme.of(context).colorScheme;
    final l10n = AppLocalizations.of(context);

    return Stack(
      fit: StackFit.expand,
      children: [
        widget.child,
        if (alert != null)
          Positioned(
            top: 0,
            left: 0,
            right: 0,
            child: SafeArea(
              bottom: false,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(12, 8, 12, 0),
                child: Dismissible(
                  key: ValueKey('msg-alert-${alert.messageId}'),
                  direction: DismissDirection.up,
                  onDismissed: (_) => _dismiss(),
                  child: Material(
                    elevation: 6,
                    color: colors.surfaceContainerHigh,
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(18),
                      side: BorderSide(color: colors.outlineVariant),
                    ),
                    clipBehavior: Clip.antiAlias,
                    child: InkWell(
                      onTap: () => _openConversation(alert),
                      child: Padding(
                        padding: const EdgeInsets.fromLTRB(12, 10, 8, 10),
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.center,
                          children: [
                            AppAvatar(
                              name: alert.senderName,
                              url: alert.senderAvatarUrl,
                              radius: 20,
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Row(
                                    children: [
                                      Flexible(
                                        child: Text(
                                          alert.senderName,
                                          maxLines: 1,
                                          overflow: TextOverflow.ellipsis,
                                          style: Theme.of(context).textTheme.titleSmall?.copyWith(
                                                fontWeight: FontWeight.w700,
                                              ),
                                        ),
                                      ),
                                      if (alert.groupTitle != null) ...[
                                        const SizedBox(width: 6),
                                        Flexible(
                                          child: Container(
                                            padding: const EdgeInsets.symmetric(
                                              horizontal: 6,
                                              vertical: 2,
                                            ),
                                            decoration: BoxDecoration(
                                              color: colors.primaryContainer,
                                              borderRadius: BorderRadius.circular(6),
                                            ),
                                            child: Text(
                                              alert.groupTitle!,
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: TextStyle(
                                                fontSize: 10.5,
                                                fontWeight: FontWeight.w600,
                                                color: colors.onPrimaryContainer,
                                              ),
                                            ),
                                          ),
                                        ),
                                      ],
                                      const SizedBox(width: 6),
                                      Text(
                                        l10n.t('chat_alert_now'),
                                        style: TextStyle(
                                          fontSize: 11,
                                          color: colors.onSurfaceVariant,
                                        ),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: 2),
                                  Text(
                                    alert.preview,
                                    maxLines: 2,
                                    overflow: TextOverflow.ellipsis,
                                    style: TextStyle(
                                      fontSize: 13,
                                      color: colors.onSurfaceVariant,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            IconButton(
                              onPressed: _dismiss,
                              icon: Icon(
                                Icons.close,
                                size: 18,
                                color: colors.onSurfaceVariant,
                              ),
                              visualDensity: VisualDensity.compact,
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
                ),
              ),
            ),
          ),
      ],
    );
  }
}
