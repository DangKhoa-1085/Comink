import 'dart:async';
import 'dart:io';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/config/app_config.dart';
import '../../../core/i18n/app_localizations.dart';
import '../../../core/i18n/locale_controller.dart';
import '../../../core/models/paged_result.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/utils/highlight.dart';
import '../../../core/utils/uuid.dart';
import '../../../core/widgets/app_avatar.dart';
import '../../../core/widgets/media_viewers.dart';
import '../../../core/widgets/states.dart';
import '../../ai/data/ai_service.dart';
import '../../auth/data/session_controller.dart';
import '../../calls/data/call_controller.dart';
import '../../calls/domain/call_format.dart';
import '../../calls/presentation/call_recordings_sheet.dart';
import '../../feed/data/feed_providers.dart';
import '../../friends/data/friends_providers.dart';
import '../../friends/presentation/block_user_dialog.dart';
import '../../locket/data/locket_providers.dart';
import '../../media/data/media_service.dart';
import '../../profile/data/public_profile_providers.dart';
import '../../reports/report_sheet.dart';
import '../data/chat_providers.dart';
import '../data/chat_realtime.dart';
import '../data/e2ee_crypto.dart';
import '../data/e2ee_manager.dart';
import '../domain/chat_models.dart';
import 'conversation_media_sheet.dart';
import 'e2ee_modals.dart';
import 'group_info_sheet.dart';
import 'message_search_page.dart';

/// Một cảm xúc hiển thị trong menu tin nhắn — khoá phải khớp `ReactionCatalog` ở backend.
class ChatReactionOption {
  const ChatReactionOption(this.key, this.emoji);

  final String key;
  final String emoji;
}

const chatReactionCatalog = <ChatReactionOption>[
  ChatReactionOption('like', '👍'),
  ChatReactionOption('love', '❤️'),
  ChatReactionOption('haha', '😂'),
  ChatReactionOption('wow', '😮'),
  ChatReactionOption('sad', '😢'),
  ChatReactionOption('angry', '😡'),
];

/// Khung chat: lịch sử tin nhắn + gửi tin văn bản (real-time sẽ bổ sung sau).
class ChatPage extends ConsumerStatefulWidget {
  const ChatPage({
    super.key,
    required this.conversationId,
    this.focusMessageId,
    this.focusTerm,
  });

  final String conversationId;

  /// Tin cần mở ngay (từ kết quả tìm kiếm) — nạp cửa sổ ngữ cảnh quanh tin này.
  final String? focusMessageId;

  /// Từ khoá đã tìm — tô sáng trong nội dung tin khi mở từ kết quả tìm kiếm.
  final String? focusTerm;

  @override
  ConsumerState<ChatPage> createState() => _ChatPageState();
}

class _PendingChatAttachment {
  const _PendingChatAttachment({
    required this.path,
    required this.fileName,
    required this.resourceType,
    required this.sizeBytes,
    this.previewBytes,
  });

  final String path;
  final String fileName;
  final String resourceType;
  final int sizeBytes;
  final Uint8List? previewBytes;
}

class _ChatPageState extends ConsumerState<ChatPage> {
  final _controller = TextEditingController();
  _PendingChatAttachment? _pendingAttachment;
  bool _sending = false;
  bool _uploading = false;

  // NC Ưu tiên 2: trả lời / sửa / chế độ ngữ cảnh quanh một tin / tô sáng từ khoá tìm kiếm.
  ChatMessage? _replyTo;
  ChatMessage? _editing;
  List<EncryptedAttachmentMeta> _editingEncryptedAttachments = const [];
  List<ChatMessage>? _contextMessages;
  String? _highlightTerm;
  String? _highlightMessageId;
  final GlobalKey _targetMessageKey = GlobalKey();
  bool _summarizing = false;

  final List<ChatMessage> _olderMessages = [];
  String? _olderCursor;
  bool _olderHasMore = false;
  bool _loadingOlder = false;
  Timer? _syncTimer;

  // NC GĐ 7: "đang nhập" và mốc đã đọc.
  StreamSubscription<void>? _typingSub;
  Timer? _typingStopTimer;
  DateTime _lastTypingSentAt = DateTime.fromMillisecondsSinceEpoch(0);
  bool _typingSent = false;
  String? _lastMarkedMessageId;

  @override
  void initState() {
    super.initState();
    // Lưới an toàn khi SignalR mất kết nối: tải lại trang mới nhất định kỳ.
    _syncTimer = Timer.periodic(const Duration(seconds: 15), (_) {
      if (!mounted || _sending) {
        return;
      }
      ref.invalidate(messagesProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
    });

    // Danh sách người đang gõ thay đổi → vẽ lại phần tiêu đề.
    _typingSub = ref
        .read(chatRealtimeProvider)
        .typingChanges
        .listen((_) => _onTypingChanged());

    // Đồng bộ khóa E2EE của hội thoại ngay khi mở khung chat.
    if (ref.read(e2eeControllerProvider).isReady) {
      unawaited(
        ref.read(e2eeControllerProvider.notifier).syncConversationKeys(widget.conversationId),
      );
    }

    // Mở từ kết quả tìm kiếm: nạp ngữ cảnh quanh tin đích sau khung hình đầu tiên.
    final focus = widget.focusMessageId;
    if (focus != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) {
          unawaited(_loadContext(focus, term: widget.focusTerm));
        }
      });
    }
  }

  @override
  void dispose() {
    _syncTimer?.cancel();
    _typingStopTimer?.cancel();
    unawaited(_typingSub?.cancel());
    // Rời khung chat khi vẫn đang gõ → báo ngừng để người kia không thấy "đang nhập" treo.
    if (_typingSent) {
      unawaited(ref
          .read(chatRealtimeProvider)
          .sendTyping(widget.conversationId, false));
    }
    _controller.dispose();
    super.dispose();
  }

  void _onTypingChanged() {
    if (mounted) {
      setState(() {});
    }
  }

  /// Gõ → báo "đang nhập" (throttle 3 giây); ngừng 5 giây thì tự báo ngừng.
  void _notifyTyping() {
    final realtime = ref.read(chatRealtimeProvider);
    final now = DateTime.now();
    if (now.difference(_lastTypingSentAt) > const Duration(seconds: 3)) {
      _lastTypingSentAt = now;
      _typingSent = true;
      unawaited(realtime.sendTyping(widget.conversationId, true));
    }

    _typingStopTimer?.cancel();
    _typingStopTimer = Timer(const Duration(seconds: 5), _stopTyping);
  }

  void _stopTyping() {
    _typingStopTimer?.cancel();
    _typingStopTimer = null;
    _lastTypingSentAt = DateTime.fromMillisecondsSinceEpoch(0);
    if (!_typingSent) {
      return;
    }
    _typingSent = false;
    unawaited(ref.read(chatRealtimeProvider).sendTyping(widget.conversationId, false));
  }

  /// Đánh dấu đã đọc tới tin mới nhất đang thấy (server chỉ tiến mốc).
  void _markRead(String messageId) {
    if (_lastMarkedMessageId == messageId) {
      return;
    }
    _lastMarkedMessageId = messageId;
    unawaited(ref.read(chatRealtimeProvider).markRead(widget.conversationId, messageId));
  }

  Future<void> _loadOlder(ChatHistory history) async {
    final cursor = _olderCursor ?? history.nextCursor;
    final canLoad = _olderMessages.isEmpty ? history.hasMore : _olderHasMore;
    if (cursor == null || !canLoad || _loadingOlder) {
      return;
    }

    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _loadingOlder = true);

    try {
      final data = await ref.read(apiClientProvider).get(
            '/api/conversations/${widget.conversationId}/messages',
            query: {'before': cursor, 'limit': 50},
          );
      final page = PagedResult.fromJson(data, ChatMessage.fromJson);
      final older = page.items.reversed.toList(growable: false);
      if (!mounted) {
        return;
      }
      setState(() {
        _olderMessages.insertAll(0, older);
        _olderCursor = page.nextCursor;
        _olderHasMore = page.hasMore;
        _loadingOlder = false;
      });
    } on ApiException catch (error) {
      if (!mounted) {
        return;
      }
      setState(() => _loadingOlder = false);
      messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
    }
  }

  Future<void> _pickAttachment() async {
    if (_sending) {
      return;
    }

    final l10n = AppLocalizations.of(context);
    final choice = await showModalBottomSheet<String>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: const Icon(Icons.image_outlined),
              title: Text(l10n.t('chat_attach_photo')),
              onTap: () => Navigator.of(sheetContext).pop('image'),
            ),
            ListTile(
              leading: const Icon(Icons.videocam_outlined),
              title: Text(l10n.t('chat_attach_video')),
              onTap: () => Navigator.of(sheetContext).pop('video'),
            ),
            ListTile(
              leading: const Icon(Icons.attach_file),
              title: Text(l10n.t('chat_attach_file')),
              onTap: () => Navigator.of(sheetContext).pop('file'),
            ),
          ],
        ),
      ),
    );
    if (!mounted || choice == null) {
      return;
    }

    final messenger = ScaffoldMessenger.of(context);
    try {
      if (choice == 'image') {
        final file = await ImagePicker().pickImage(
          source: ImageSource.gallery,
          imageQuality: 85,
          maxWidth: 1920,
        );
        if (file == null) {
          return;
        }
        final bytes = await file.readAsBytes();
        if (bytes.length > MediaService.maxImageBytes) {
          messenger.showSnackBar(
            SnackBar(content: Text(l10n.error('MEDIA_TOO_LARGE'))),
          );
          return;
        }
        setState(() {
          _pendingAttachment = _PendingChatAttachment(
            path: file.path,
            fileName: file.name,
            resourceType: 'Image',
            sizeBytes: bytes.length,
            previewBytes: bytes,
          );
        });
      } else if (choice == 'video') {
        final file = await ImagePicker().pickVideo(source: ImageSource.gallery);
        if (file == null) {
          return;
        }
        final size = await file.length();
        if (size > E2eeCrypto.maxEncryptedFileBytes) {
          messenger.showSnackBar(
            SnackBar(content: Text(l10n.t('e2ee_media_too_large'))),
          );
          return;
        }
        setState(() {
          _pendingAttachment = _PendingChatAttachment(
            path: file.path,
            fileName: file.name,
            resourceType: 'Video',
            sizeBytes: size,
          );
        });
      } else if (choice == 'file') {
        final picked = await FilePicker.pickFile(
          type: FileType.custom,
          allowedExtensions: const [
            'pdf',
            'doc',
            'docx',
            'xls',
            'xlsx',
            'ppt',
            'pptx',
            'txt',
            'zip',
          ],
        );
        if (picked == null || picked.path == null || picked.path!.isEmpty) {
          return;
        }
        if (MediaService.mimeTypeForFileName(picked.name) == null) {
          messenger.showSnackBar(
            SnackBar(content: Text(l10n.error('MEDIA_UNSUPPORTED_TYPE'))),
          );
          return;
        }
        final fileSize = await File(picked.path!).length();
        if (fileSize > E2eeCrypto.maxEncryptedFileBytes) {
          messenger.showSnackBar(
            SnackBar(content: Text(l10n.t('e2ee_media_too_large'))),
          );
          return;
        }
        setState(() {
          _pendingAttachment = _PendingChatAttachment(
            path: picked.path!,
            fileName: picked.name,
            resourceType: 'File',
            sizeBytes: fileSize,
          );
        });
      }
    } catch (_) {
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(content: Text(l10n.error('MEDIA_UPLOAD_FAILED'))),
        );
      }
    }
  }

  /// Nạp cửa sổ ngữ cảnh quanh `messageId` rồi cuộn tới tin đó; nếu có `term` thì tô sáng từ khoá.
  Future<void> _loadContext(String messageId, {String? term}) async {
    try {
      final data = await ref.read(apiClientProvider).get(
            '/api/conversations/${widget.conversationId}/messages/$messageId/context',
            query: {'limit': 31},
          );
      if (data is! Map) {
        return;
      }

      final items = (data['items'] as List<dynamic>? ?? const [])
          .whereType<Map>()
          .map((item) => ChatMessage.fromJson(item.cast<String, dynamic>()))
          .toList(growable: false);
      if (mounted) {
        setState(() {
          _contextMessages = items;
          _highlightMessageId = messageId;
          if (term != null && term.trim().isNotEmpty) {
            _highlightTerm = term.trim();
          }
        });
        _scrollToTarget();
      }
    } on ApiException {
      // Tin không còn hoặc mất mạng: giữ khung chat hiện tại.
    }
  }

  /// Cuộn tới tin đang được tô sáng sau khi danh sách đã dựng xong.
  void _scrollToTarget() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final targetContext = _targetMessageKey.currentContext;
      if (targetContext == null) {
        return;
      }

      unawaited(
        Scrollable.ensureVisible(
          targetContext,
          alignment: 0.4,
          duration: const Duration(milliseconds: 250),
          curve: Curves.easeOut,
        ),
      );
    });
  }

  /// Nhảy tới một tin: đã có trong khung thì cuộn + tô sáng, chưa có thì nạp ngữ cảnh.
  Future<void> _jumpToMessage(String messageId, {String? term}) async {
    final history = ref.read(messagesProvider(widget.conversationId)).asData?.value;
    final loadedIds = <String>{
      if (_contextMessages != null) ..._contextMessages!.map((message) => message.id),
      ..._olderMessages.map((message) => message.id),
      if (history != null) ...history.messages.map((message) => message.id),
    };

    if (loadedIds.contains(messageId)) {
      setState(() {
        _highlightMessageId = messageId;
        if (term != null && term.trim().isNotEmpty) {
          _highlightTerm = term.trim();
        }
      });
      _scrollToTarget();
      return;
    }

    await _loadContext(messageId, term: term);
  }

  Future<bool> _ensureE2eeReadyForWrite() async {
    final l10n = AppLocalizations.of(context);
    var e2eeState = ref.read(e2eeControllerProvider);
    if (e2eeState.isReady) {
      return true;
    }

    final userId = ref.read(sessionControllerProvider).user?.id;
    if (userId == null || userId.isEmpty) {
      return false;
    }

    if (e2eeState.status == E2eeStatus.idle || e2eeState.status == E2eeStatus.loading) {
      await ref.read(e2eeControllerProvider.notifier).initForUser(userId);
      if (!mounted) return false;
      e2eeState = ref.read(e2eeControllerProvider);
      if (e2eeState.isReady) return true;
    }

    final unlocked = await showE2eePinDialog(
      context,
      userId: userId,
      isSetup: e2eeState.status == E2eeStatus.needsSetup,
    );
    if (!mounted) return false;
    if (!unlocked || !ref.read(e2eeControllerProvider).isReady) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(l10n.t('e2ee_unlock_required'))),
      );
      return false;
    }
    unawaited(
      ref.read(e2eeControllerProvider.notifier).syncConversationKeys(widget.conversationId),
    );
    return true;
  }

  Future<void> _openAiSummarize() async {
    if (_summarizing) return;
    final l10n = AppLocalizations.of(context);
    setState(() => _summarizing = true);

    try {
      final lang = ref.read(localeControllerProvider).languageCode;
      final res = await ref
          .read(aiServiceProvider)
          .summarizeConversation(widget.conversationId, language: lang);
      if (!mounted) return;
      await showDialog<void>(
        context: context,
        builder: (dialogContext) => AlertDialog(
          title: Row(
            children: [
              Icon(Icons.auto_awesome, color: Theme.of(dialogContext).colorScheme.primary),
              const SizedBox(width: 8),
              Expanded(child: Text(l10n.t('ai_summarize_title'))),
            ],
          ),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  l10n.t('ai_summarize_count', {
                    'count': '${res.summarizedMessageCount}',
                  }),
                  style: TextStyle(
                    fontSize: 12,
                    color: Theme.of(dialogContext).colorScheme.onSurfaceVariant,
                  ),
                ),
                const SizedBox(height: 10),
                SelectableText(res.summary, style: const TextStyle(height: 1.45)),
              ],
            ),
          ),
          actions: [
            FilledButton(
              onPressed: () => Navigator.pop(dialogContext),
              child: Text(l10n.t('common_close')),
            ),
          ],
        ),
      );
    } on ApiException catch (error) {
      if (!mounted) return;
      if (error.code == 'AI_NO_MESSAGES_TO_SUMMARIZE') {
        await showDialog<void>(
          context: context,
          builder: (dialogContext) => AlertDialog(
            title: Text(l10n.t('ai_summarize_title')),
            content: Text(l10n.t('ai_summarize_disabled_e2ee')),
            actions: [
              FilledButton(
                onPressed: () => Navigator.pop(dialogContext),
                child: Text(l10n.t('common_ok')),
              ),
            ],
          ),
        );
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(l10n.error(error.code))),
        );
      }
    } finally {
      if (mounted) {
        setState(() => _summarizing = false);
      }
    }
  }

  void _startReply(ChatMessage message) {
    setState(() {
      _editing = null;
      _editingEncryptedAttachments = const [];
      _replyTo = message;
    });
  }

  Future<void> _startEdit(ChatMessage message) async {
    var initialText = message.content ?? '';
    var attachments = const <EncryptedAttachmentMeta>[];
    final isE2ee =
        message.isEncrypted || E2eeCrypto.parseE2eeEnvelope(message.content) != null;
    if (isE2ee && message.content != null) {
      final dec = await ref
          .read(e2eeControllerProvider.notifier)
          .decryptMessageContent(widget.conversationId, message.content, isEncryptedHint: true);
      if (dec.failed) {
        if (mounted) _showError('E2EE_INVALID_ENVELOPE');
        return;
      }
      initialText = dec.text;
      attachments = dec.attachments;
    }
    if (!mounted) return;
    setState(() {
      _replyTo = null;
      _editing = message;
      _editingEncryptedAttachments = attachments;
      _controller.text = initialText;
    });
  }

  void _clearComposerAction() {
    setState(() {
      _replyTo = null;
      if (_editing != null) {
        _editing = null;
        _editingEncryptedAttachments = const [];
        _controller.clear();
      }
    });
  }

  Future<void> _react(ChatMessage message, String reaction) async {
    final mine = message.reactions.any(
      (item) => item.reaction == reaction && item.reactedByMe,
    );
    try {
      final path =
          '/api/conversations/${widget.conversationId}/messages/${message.id}/reactions';
      if (mine) {
        await ref.read(apiClientProvider).delete('$path/${Uri.encodeComponent(reaction)}');
      } else {
        await ref.read(apiClientProvider).post(path, data: {'reaction': reaction});
      }
      ref.invalidate(messagesProvider(widget.conversationId));
    } on ApiException catch (error) {
      if (mounted) {
        _showError(error.code);
      }
    }
  }

  Future<void> _recall(ChatMessage message) async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: Text(l10n.t('chat_recall_confirm')),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: Text(l10n.t('common_cancel')),
          ),
          TextButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(l10n.t('chat_recall')),
          ),
        ],
      ),
    );
    if (confirmed != true) {
      return;
    }

    try {
      await ref.read(apiClientProvider).delete(
            '/api/conversations/${widget.conversationId}/messages/${message.id}',
          );
      ref.invalidate(messagesProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
      if (_editing?.id == message.id) {
        _clearComposerAction();
      }
      if (_replyTo?.id == message.id) {
        setState(() => _replyTo = null);
      }
    } on ApiException catch (error) {
      if (mounted) {
        _showError(error.code);
      }
    }
  }

  Future<void> _pin(ChatMessage message, bool isPinned) async {
    try {
      final path = '/api/conversations/${widget.conversationId}/pinned/${message.id}';
      if (isPinned) {
        await ref.read(apiClientProvider).delete(path);
      } else {
        await ref.read(apiClientProvider).put(path);
      }
      ref.invalidate(pinnedMessagesProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
    } on ApiException catch (error) {
      if (mounted) {
        _showError(error.code);
      }
    }
  }

  Future<void> _forward(ChatMessage message) async {
    final l10n = AppLocalizations.of(context);
    try {
      final data = await ref.read(apiClientProvider).get(
            '/api/conversations',
            query: {'limit': 50},
          );
      final page = PagedResult.fromJson(data, ConversationSummary.fromJson);
      if (!mounted) {
        return;
      }

      final target = await showModalBottomSheet<ConversationSummary>(
        context: context,
        isScrollControlled: true,
        builder: (sheetContext) => SafeArea(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Padding(
                padding: const EdgeInsets.all(16),
                child: Text(
                  l10n.t('chat_forward_to'),
                  style: Theme.of(sheetContext).textTheme.titleMedium,
                ),
              ),
              Flexible(
                child: ListView.builder(
                  shrinkWrap: true,
                  itemCount: page.items.length,
                  itemBuilder: (context, index) {
                    final conversation = page.items[index];
                    return ListTile(
                      leading: const Icon(Icons.chat_bubble_outline),
                      title: Text(conversation.displayTitle),
                      subtitle: Text(conversation.isGroup
                          ? l10n.t('chat_group')
                          : (conversation.peer?.userName ?? '')),
                      onTap: () => Navigator.of(sheetContext).pop(conversation),
                    );
                  },
                ),
              ),
            ],
          ),
        ),
      );
      if (target == null) {
        return;
      }

      final isE2ee =
          message.isEncrypted || E2eeCrypto.parseE2eeEnvelope(message.content) != null;
      if (isE2ee) {
        if (!await _ensureE2eeReadyForWrite()) {
          return;
        }
        final e2ee = ref.read(e2eeControllerProvider.notifier);
        final dec = await e2ee.decryptMessageContent(
          widget.conversationId,
          message.content,
          isEncryptedHint: true,
        );
        if (dec.failed) {
          if (mounted) _showError('E2EE_INVALID_ENVELOPE');
          return;
        }

        final mediaService = ref.read(mediaServiceProvider);
        final newMediaIds = <String>[];
        final newMetas = <EncryptedAttachmentMeta>[];

        for (final att in message.attachments) {
          final attId = att.mediaId;
          EncryptedAttachmentMeta? sourceMeta;
          for (final item in dec.attachments) {
            if (item.mediaId == attId) {
              sourceMeta = item;
              break;
            }
          }
          sourceMeta ??= attId != null ? e2ee.getAttachmentMeta(attId) : null;
          if (sourceMeta == null) continue;

          final decryptedFile = await e2ee.resolveDecryptedMediaFile(
            mediaId: sourceMeta.mediaId,
            url: att.url,
            fallbackFileName: sourceMeta.name,
          );
          final plainBytes = await decryptedFile.readAsBytes();
          final cenc = await E2eeCrypto.encryptBytesToCenc(plainBytes);
          final asset = await mediaService.uploadEncryptedBytes(
            cenc.encryptedBytes,
            logicalResourceType: att.resourceType,
            originalFileName: sourceMeta.name,
            originalMimeType: sourceMeta.mimeType,
          );
          newMediaIds.add(asset.id);
          newMetas.add(
            EncryptedAttachmentMeta(
              mediaId: asset.id,
              key: cenc.keyBase64,
              iv: cenc.ivBase64,
              mimeType: sourceMeta.mimeType,
              name: sourceMeta.name,
              size: plainBytes.length,
              resourceType: att.resourceType,
            ),
          );
        }

        final encryptedPayload = await e2ee.encryptOutgoingMessage(
          target.id,
          text: dec.text.trim().isEmpty ? null : dec.text,
          attachments: newMetas,
        );
        await ref.read(apiClientProvider).post(
              '/api/conversations/${target.id}/messages',
              data: {
                'clientMessageId': generateUuidV4(),
                'content': encryptedPayload,
                'isEncrypted': true,
                if (newMediaIds.isNotEmpty) 'mediaIds': newMediaIds,
              },
            );
      } else {
        await ref.read(apiClientProvider).post(
              '/api/conversations/${target.id}/messages/forward',
              data: {
                'sourceMessageId': message.id,
                'clientMessageId': generateUuidV4(),
              },
            );
      }
      if (target.id == widget.conversationId) {
        ref.invalidate(messagesProvider(widget.conversationId));
      }
      ref.invalidate(conversationsProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(l10n.t('chat_forwarded'))),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        _showError(error.code);
      }
    }
  }

  Future<void> _mute(String duration) async {
    final l10n = AppLocalizations.of(context);
    try {
      await ref.read(apiClientProvider).put(
            '/api/conversations/${widget.conversationId}/mute',
            data: {'duration': duration},
          );
      ref.invalidate(conversationDetailProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              duration == 'Off' ? l10n.t('chat_unmuted') : l10n.t('chat_muted'),
            ),
          ),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        _showError(error.code);
      }
    }
  }

  void _showError(String code) {
    final l10n = AppLocalizations.of(context);
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(l10n.error(code))),
    );
  }

  Future<void> _openSearch() async {
    final selection = await Navigator.of(context).push<MessageSearchSelection>(
      MaterialPageRoute(
        builder: (_) => MessageSearchPage(conversationId: widget.conversationId),
      ),
    );
    if (selection != null) {
      // Luôn dùng cửa sổ ngữ cảnh cho kết quả tìm kiếm: đảm bảo tin đích được dựng để cuộn tới
      // (ListView thường chỉ dựng item đang nhìn thấy).
      await _loadContext(selection.result.messageId, term: selection.query);
    }
  }

  Future<void> _showPinnedSheet() async {
    final l10n = AppLocalizations.of(context);
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      builder: (sheetContext) => Consumer(
        builder: (context, ref, _) {
          final pinned = ref.watch(pinnedMessagesProvider(widget.conversationId));
          return SafeArea(
            child: SizedBox(
              height: MediaQuery.sizeOf(context).height * 0.55,
              child: pinned.when(
                data: (value) => value.pinned.isEmpty
                    ? Center(child: Text(l10n.t('chat_no_pinned')))
                    : ListView(
                        children: [
                          Padding(
                            padding: const EdgeInsets.all(16),
                            child: Text(
                              l10n.t('chat_pinned_count', {'count': '${value.pinned.length}'}),
                              style: Theme.of(context).textTheme.titleMedium,
                            ),
                          ),
                          for (final item in value.pinned)
                            ListTile(
                              title: item.message.isDeleted
                                  ? Text(
                                      l10n.t('chat_recalled'),
                                      maxLines: 2,
                                      overflow: TextOverflow.ellipsis,
                                    )
                                  : _EncryptedPreviewInline(
                                      conversationId: widget.conversationId,
                                      rawContent: item.message.content,
                                      isEncrypted: item.message.isEncrypted,
                                      fallbackLabel: l10n.t('chat_image'),
                                      maxLines: 2,
                                    ),
                              subtitle: Text(
                                '${l10n.t('chat_pinned_by')} ${item.pinnedByDisplayName}',
                              ),
                              trailing: IconButton(
                                icon: const Icon(Icons.push_pin_outlined),
                                tooltip: l10n.t('chat_unpin'),
                                onPressed: () {
                                  unawaited(_pin(item.message, true));
                                  Navigator.of(sheetContext).pop();
                                },
                              ),
                              onTap: () {
                                Navigator.of(sheetContext).pop();
                                unawaited(_jumpToMessage(item.message.id));
                              },
                            ),
                        ],
                      ),
                loading: () => const Center(child: CircularProgressIndicator()),
                error: (_, _) => Center(child: Text(l10n.t('chat_pinned_error'))),
              ),
            ),
          );
        },
      ),
    );
  }

  Future<void> _showMuteSheet() async {
    final l10n = AppLocalizations.of(context);
    final detail = ref.read(conversationDetailProvider(widget.conversationId)).asData?.value;
    const durations = ['Off', 'OneHour', 'EightHours', 'OneWeek', 'Forever'];
    final labels = {
      'Off': l10n.t('chat_mute_off'),
      'OneHour': l10n.t('chat_mute_1h'),
      'EightHours': l10n.t('chat_mute_8h'),
      'OneWeek': l10n.t('chat_mute_1w'),
      'Forever': l10n.t('chat_mute_forever'),
    };

    final choice = await showModalBottomSheet<String>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (detail?.isMuted ?? false)
              ListTile(
                leading: const Icon(Icons.notifications_active_outlined),
                title: Text(l10n.t('chat_unmute')),
                onTap: () => Navigator.of(sheetContext).pop('Off'),
              ),
            for (final duration in durations.where((value) => value != 'Off'))
              ListTile(
                leading: const Icon(Icons.notifications_off_outlined),
                title: Text(labels[duration] ?? duration),
                onTap: () => Navigator.of(sheetContext).pop(duration),
              ),
          ],
        ),
      ),
    );
    if (choice != null) {
      await _mute(choice);
    }
  }

  Future<void> _blockPeer(ConversationPeer peer) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final confirmed = await showBlockUserConfirmDialog(
      context,
      displayName: peer.displayName,
    );
    if (!confirmed || !mounted) {
      return;
    }

    try {
      await ref.read(apiClientProvider).post('/api/blocks/${peer.userId}');
      _invalidateBlockCaches(peer.userId);
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('block_success'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _unblockPeer(ConversationPeer peer) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(apiClientProvider).delete('/api/blocks/${peer.userId}');
      _invalidateBlockCaches(peer.userId);
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(content: Text(l10n.t('block_unblocked_success'))),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  void _invalidateBlockCaches(String userId) {
    ref.invalidate(conversationDetailProvider(widget.conversationId));
    ref.invalidate(conversationsProvider);
    ref.invalidate(friendsProvider);
    ref.invalidate(blockedUsersProvider);
    ref.invalidate(publicProfileProvider(userId));
    ref.invalidate(userPostsProvider(userId));
    ref.invalidate(feedProvider);
    ref.invalidate(locketsProvider);
  }

  Future<void> _showMessageActions(ChatMessage message) async {
    final l10n = AppLocalizations.of(context);
    final currentUserId = ref.read(sessionControllerProvider).user?.id ?? '';
    final isMine = message.senderId == currentUserId;
    final pinned = ref.read(pinnedMessagesProvider(widget.conversationId)).asData?.value;
    final isPinned = pinned?.pinned.any((item) => item.message.id == message.id) ?? false;
    final withinWindow =
        DateTime.now().difference(message.createdAt) <= const Duration(hours: 24);
    final editable = isMine &&
        !message.isDeleted &&
        withinWindow &&
        message.type != 'System' &&
        message.type != 'Call';

    await showModalBottomSheet<void>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (!message.isDeleted)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 8),
                // Wrap để 6 cảm xúc luôn hiện đủ, không bị cắt trên màn hình hẹp.
                child: Wrap(
                  alignment: WrapAlignment.center,
                  spacing: 4,
                  runSpacing: 4,
                  children: [
                    for (final reaction in chatReactionCatalog)
                      InkWell(
                        borderRadius: BorderRadius.circular(24),
                        onTap: () {
                          Navigator.of(sheetContext).pop();
                          unawaited(_react(message, reaction.key));
                        },
                        child: Container(
                          width: 44,
                          height: 44,
                          alignment: Alignment.center,
                          child: Text(reaction.emoji, style: const TextStyle(fontSize: 24)),
                        ),
                      ),
                  ],
                ),
              ),
            if (!message.isDeleted)
              ListTile(
                leading: const Icon(Icons.reply),
                title: Text(l10n.t('chat_reply')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  _startReply(message);
                },
              ),
            if (!message.isDeleted)
              ListTile(
                leading: const Icon(Icons.forward),
                title: Text(l10n.t('chat_forward')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  unawaited(_forward(message));
                },
              ),
            if (!message.isDeleted)
              ListTile(
                leading: Icon(isPinned ? Icons.push_pin : Icons.push_pin_outlined),
                title: Text(isPinned ? l10n.t('chat_unpin') : l10n.t('chat_pin')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  unawaited(_pin(message, isPinned));
                },
              ),
            if (!message.isDeleted && message.content != null)
              ListTile(
                leading: const Icon(Icons.copy),
                title: Text(l10n.t('chat_copy')),
                onTap: () async {
                  Navigator.of(sheetContext).pop();
                  var toCopy = message.content!;
                  if (message.isEncrypted ||
                      E2eeCrypto.parseE2eeEnvelope(toCopy) != null) {
                    final dec = await ref
                        .read(e2eeControllerProvider.notifier)
                        .decryptMessageContent(
                          widget.conversationId,
                          toCopy,
                          isEncryptedHint: true,
                        );
                    if (!dec.failed && dec.text.trim().isNotEmpty) {
                      toCopy = dec.text;
                    }
                  }
                  await Clipboard.setData(ClipboardData(text: toCopy));
                },
              ),
            if (editable)
              ListTile(
                leading: const Icon(Icons.edit_outlined),
                title: Text(l10n.t('chat_edit')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  unawaited(_startEdit(message));
                },
              ),
            if (editable)
              ListTile(
                leading: const Icon(Icons.undo),
                title: Text(l10n.t('chat_recall')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  unawaited(_recall(message));
                },
              ),
            if (!isMine && !message.isDeleted && message.type != 'System')
              ListTile(
                leading: Icon(
                  Icons.flag_outlined,
                  color: Theme.of(context).colorScheme.error,
                ),
                title: Text(l10n.t('report_action')),
                onTap: () {
                  Navigator.of(sheetContext).pop();
                  unawaited(
                    showReportSheet(
                      context,
                      targetType: 'Message',
                      targetId: message.id,
                    ),
                  );
                },
              ),
          ],
        ),
      ),
    );
  }


  Future<void> _submitEdit(String text) async {
    final editing = _editing;
    if (editing == null || text.isEmpty || _sending) {
      return;
    }

    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final isE2ee = editing.isEncrypted ||
        E2eeCrypto.parseE2eeEnvelope(editing.content) != null ||
        ref.read(e2eeControllerProvider).isReady;

    if (isE2ee && !await _ensureE2eeReadyForWrite()) {
      return;
    }

    setState(() => _sending = true);
    try {
      String payloadContent = text;
      var sendEncrypted = false;
      if (isE2ee) {
        payloadContent = await ref
            .read(e2eeControllerProvider.notifier)
            .encryptOutgoingMessage(
              widget.conversationId,
              text: text,
              attachments: _editingEncryptedAttachments,
            );
        sendEncrypted = true;
      }

      await ref.read(apiClientProvider).patch(
            '/api/conversations/${widget.conversationId}/messages/${editing.id}',
            data: {
              'content': payloadContent,
              if (sendEncrypted) 'isEncrypted': true,
            },
          );
      _controller.clear();
      if (mounted) {
        setState(() {
          _editing = null;
          _editingEncryptedAttachments = const [];
        });
      }
      ref.invalidate(messagesProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
    } on ApiException catch (error) {
      messenger.showSnackBar(
        SnackBar(content: Text('${l10n.t('chat_error')}: ${l10n.error(error.code)}')),
      );
    } finally {
      if (mounted) {
        setState(() => _sending = false);
      }
    }
  }

  Future<void> _send() async {
    final text = _controller.text.trim();

    // Đang sửa: PATCH nội dung, không tạo tin mới (NC Ưu tiên 2).
    if (_editing != null) {
      await _submitEdit(text);
      return;
    }

    if ((text.isEmpty && _pendingAttachment == null) || _sending) {
      return;
    }

    if (!await _ensureE2eeReadyForWrite()) {
      return;
    }
    if (!mounted) return;

    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _sending = true);

    try {
      final mediaIds = <String>[];
      final encryptedMetas = <EncryptedAttachmentMeta>[];
      final pending = _pendingAttachment;
      if (pending != null) {
        setState(() => _uploading = true);
        final plainBytes = await File(pending.path).readAsBytes();
        if (plainBytes.length > E2eeCrypto.maxEncryptedFileBytes) {
          throw const ApiException(code: 'MEDIA_TOO_LARGE');
        }
        final mimeType = MediaService.mimeTypeForFileName(pending.fileName) ??
            (pending.resourceType == 'Image'
                ? 'image/jpeg'
                : pending.resourceType == 'Video'
                    ? 'video/mp4'
                    : 'application/octet-stream');
        final cenc = await E2eeCrypto.encryptBytesToCenc(plainBytes);
        final asset = await ref.read(mediaServiceProvider).uploadEncryptedBytes(
              cenc.encryptedBytes,
              logicalResourceType: pending.resourceType,
              originalFileName: pending.fileName,
              originalMimeType: mimeType,
            );
        mediaIds.add(asset.id);
        encryptedMetas.add(
          EncryptedAttachmentMeta(
            mediaId: asset.id,
            key: cenc.keyBase64,
            iv: cenc.ivBase64,
            mimeType: mimeType,
            name: pending.fileName,
            size: plainBytes.length,
            resourceType: pending.resourceType,
          ),
        );
        if (mounted) {
          setState(() => _uploading = false);
        }
      }

      final cipherPayload = await ref
          .read(e2eeControllerProvider.notifier)
          .encryptOutgoingMessage(
            widget.conversationId,
            text: text.isEmpty ? null : text,
            attachments: encryptedMetas,
          );

      await ref.read(apiClientProvider).post(
        '/api/conversations/${widget.conversationId}/messages',
        data: {
          'clientMessageId': generateUuidV4(),
          'content': cipherPayload,
          'isEncrypted': true,
          if (mediaIds.isNotEmpty) 'mediaIds': mediaIds,
          if (_replyTo != null) 'replyToMessageId': _replyTo!.id,
        },
      );
      _controller.clear();
      if (mounted) {
        setState(() {
          _pendingAttachment = null;
          _replyTo = null;
        });
      }
      ref.invalidate(messagesProvider(widget.conversationId));
      ref.invalidate(conversationsProvider);
      _stopTyping();
    } on ApiException catch (error) {
      messenger.showSnackBar(
        SnackBar(content: Text('${l10n.t('chat_error')}: ${l10n.error(error.code)}')),
      );
    } finally {
      if (mounted) {
        setState(() {
          _sending = false;
          _uploading = false;
        });
      }
    }
  }

  /// Dòng trạng thái dưới tên hội thoại: "đang nhập…" → "Đang hoạt động" → "Truy cập lần cuối…".
  String? _statusText(
    BuildContext context,
    AppLocalizations l10n,
    ConversationDetail? detail,
    String currentUserId,
  ) {
    if (detail == null) {
      return null;
    }

    // Tiêu đề chỉ còn trạng thái presence; "đang nhập" hiện ngay trên khung nhập.
    if (detail.isGroup) {
      final online = detail.members.where((member) => member.isOnline).length;
      return '${detail.members.length} ${l10n.t('chat_members')} · '
          '$online ${l10n.t('chat_online_suffix')}';
    }

    ConversationPeer? peer;
    for (final member in detail.members) {
      if (member.userId != currentUserId) {
        peer = member;
        break;
      }
    }
    if (peer == null) {
      return null;
    }

    if (peer.isOnline) {
      return l10n.t('chat_online');
    }
    if (peer.lastSeenAt != null) {
      return '${l10n.t('chat_last_seen')} ${_formatMoment(context, peer.lastSeenAt!)}';
    }
    return l10n.t('chat_offline');
  }

  /// Dòng "đang nhập" hiển thị ngay trên khung nhập (1–1: tên người kia; nhóm: tối đa 3 tên + N).
  String _typingText(
    AppLocalizations l10n,
    ConversationDetail? detail,
    String currentUserId,
  ) {
    if (detail == null) {
      return '';
    }

    final typingIds = ref
        .read(chatRealtimeProvider)
        .typingUserIds(widget.conversationId)
      ..remove(currentUserId);
    if (typingIds.isEmpty) {
      return '';
    }

    final names = detail.members
        .where((member) => typingIds.contains(member.userId))
        .map((member) => member.displayName)
        .where((name) => name.isNotEmpty)
        .toList(growable: false);

    if (detail.isGroup) {
      if (names.isEmpty) {
        return l10n.t('chat_typing_many');
      }
      // Một người dùng câu số ít ("bob is typing..."), nhiều người dùng số nhiều.
      if (names.length == 1) {
        return '${names.first} ${l10n.t('chat_typing')}';
      }
      final visible = names.length > 3 ? names.sublist(0, 3) : names;
      final more = names.length > 3
          ? ' ${l10n.t('chat_and_more', {'count': '${names.length - 3}'})}'
          : '';
      return '${visible.join(', ')}$more ${l10n.t('chat_typing_many')}';
    }

    ConversationPeer? peer;
    for (final member in detail.members) {
      if (member.userId != currentUserId) {
        peer = member;
        break;
      }
    }
    return '${peer?.displayName ?? ''} ${l10n.t('chat_typing')}'.trim();
  }

  String _formatMoment(BuildContext context, DateTime time) {
    final material = MaterialLocalizations.of(context);
    final now = DateTime.now();
    final sameDay = now.year == time.year && now.month == time.month && now.day == time.day;
    if (sameDay) {
      return material.formatTimeOfDay(
        TimeOfDay.fromDateTime(time),
        alwaysUse24HourFormat: MediaQuery.alwaysUse24HourFormatOf(context),
      );
    }
    return material.formatShortDate(time);
  }

  Future<void> _openGroupInfo() async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final left = await showGroupInfoSheet(
      context,
      conversationId: widget.conversationId,
    );
    if (left == true && mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('chat_group_left'))));
      if (context.canPop()) {
        context.pop();
      } else {
        context.go('/chats');
      }
    }
  }

  /// Nhãn "Đã gửi"/"Đã đọc"/"Đã xem bởi N" cho tin CUỐI của chính mình (NC GĐ 7).
  String? _readLabel(
    AppLocalizations l10n,
    ConversationDetail? detail,
    String currentUserId,
    ChatMessage? lastOwnMessage,
  ) {
    if (detail == null || lastOwnMessage == null) {
      return null;
    }

    if (detail.isGroup) {
      final readers = detail.members
          .where((member) =>
              member.userId != currentUserId &&
              member.lastReadAt != null &&
              !member.lastReadAt!.isBefore(lastOwnMessage.createdAt))
          .toList()
        ..sort((first, second) => first.lastReadAt!.compareTo(second.lastReadAt!));

      final names = readers
          .map((member) => member.displayName)
          .where((name) => name.isNotEmpty)
          .toList(growable: false);
      if (names.isEmpty) {
        return l10n.t('chat_sent');
      }

      final visible = names.length > 3 ? names.sublist(0, 3) : names;
      final more = names.length > 3
          ? ' ${l10n.t('chat_and_more', {'count': '${names.length - 3}'})}'
          : '';
      return '${l10n.t('chat_seen_by')} ${visible.join(', ')}$more';
    }

    ConversationPeer? peer;
    for (final member in detail.members) {
      if (member.userId != currentUserId) {
        peer = member;
        break;
      }
    }
    final lastReadAt = peer?.lastReadAt;
    final read = lastReadAt != null && !lastReadAt.isBefore(lastOwnMessage.createdAt);
    return read ? l10n.t('chat_read') : l10n.t('chat_sent');
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final session = ref.watch(sessionControllerProvider);
    final currentUserId = session.user?.id ?? '';
    final detail = ref.watch(conversationDetailProvider(widget.conversationId));
    final messages = ref.watch(messagesProvider(widget.conversationId));

    final detailValue = detail.asData?.value;
    final isBlockedByMe = detailValue?.isBlockedByMe ?? false;
    final isBlockedByPeer = detailValue?.isBlockedByPeer ?? false;
    final isBlocked = isBlockedByMe || isBlockedByPeer;
    final e2eeState = ref.watch(e2eeControllerProvider);
    final pinnedValue = ref.watch(pinnedMessagesProvider(widget.conversationId)).asData?.value;
    final pinnedCount = pinnedValue?.pinned.length ?? 0;

    ref.listen<E2eeState>(e2eeControllerProvider, (previous, next) {
      if (previous?.status != E2eeStatus.ready && next.isReady) {
        unawaited(
          ref.read(e2eeControllerProvider.notifier).syncConversationKeys(widget.conversationId),
        );
      }
    });

    // Tin mới (hoặc mở khung chat) → đánh dấu đã đọc; server chỉ tiến mốc nên gọi lại vô hại.
    ref.listen(messagesProvider(widget.conversationId), (previous, next) {
      final history = next.asData?.value;
      if (history != null && history.messages.isNotEmpty) {
        _markRead(history.messages.last.id);
      }
    });

    final title = detailValue?.displayTitle(currentUserId) ?? l10n.t('chats_title');
    final statusText = _statusText(context, l10n, detailValue, currentUserId);
    final typingText = _typingText(l10n, detailValue, currentUserId);
    final colors = Theme.of(context).colorScheme;

    ConversationPeer? directPeer;
    if (detailValue != null && !detailValue.isGroup) {
      for (final member in detailValue.members) {
        if (member.userId != currentUserId) {
          directPeer = member;
          break;
        }
      }
    }

    final headerContent = Row(
      children: [
        if (detailValue?.isGroup == true)
          (detailValue!.avatarUrl != null && detailValue.avatarUrl!.isNotEmpty
              ? AppAvatar(
                  name: title,
                  url: detailValue.avatarUrl,
                  radius: 18,
                )
              : CircleAvatar(
                  radius: 18,
                  backgroundColor: colors.primaryContainer,
                  child: Icon(Icons.groups, size: 20, color: colors.onPrimaryContainer),
                ))
        else
          Stack(
            clipBehavior: Clip.none,
            children: [
              AppAvatar(
                name: title,
                url: directPeer?.avatarUrl,
                radius: 18,
              ),
              if (directPeer?.isOnline == true)
                Positioned(
                  right: 0,
                  bottom: 0,
                  child: Container(
                    width: 10,
                    height: 10,
                    decoration: BoxDecoration(
                      color: const Color(0xFF10B981),
                      shape: BoxShape.circle,
                      border: Border.all(color: colors.surface, width: 1.5),
                    ),
                  ),
                ),
            ],
          ),
        const SizedBox(width: 10),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Row(
                children: [
                  Flexible(
                    child: Text(
                      title,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 15.5, fontWeight: FontWeight.w700),
                    ),
                  ),
                  if (e2eeState.isReady) ...[
                    const SizedBox(width: 6),
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 5, vertical: 1.5),
                      decoration: BoxDecoration(
                        color: const Color(0xFF10B981).withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(8),
                        border: Border.all(
                          color: const Color(0xFF10B981).withValues(alpha: 0.4),
                        ),
                      ),
                      child: const Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Icon(Icons.lock_outline, size: 10.5, color: Color(0xFF059669)),
                          SizedBox(width: 2),
                          Text(
                            'E2EE',
                            style: TextStyle(
                              fontSize: 9.5,
                              fontWeight: FontWeight.w700,
                              color: Color(0xFF059669),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ],
                ],
              ),
              if (statusText != null)
                Text(
                  statusText,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w500,
                    color: directPeer?.isOnline == true
                        ? const Color(0xFF10B981)
                        : colors.onSurfaceVariant,
                  ),
                ),
            ],
          ),
        ),
      ],
    );

    return Scaffold(
      appBar: AppBar(
        titleSpacing: 0,
        title: directPeer != null
            ? InkWell(
                borderRadius: BorderRadius.circular(12),
                onTap: () => context.push('/users/${directPeer!.userId}'),
                child: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 4, horizontal: 4),
                  child: headerContent,
                ),
              )
            : detailValue?.isGroup == true
                ? InkWell(
                    borderRadius: BorderRadius.circular(12),
                    onTap: () => unawaited(_openGroupInfo()),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(vertical: 4, horizontal: 4),
                      child: headerContent,
                    ),
                  )
                : headerContent,
        shape: Border(bottom: BorderSide(color: colors.outlineVariant)),
        actions: [
          if (!isBlocked) ...[
            IconButton(
              tooltip: l10n.t('call_audio'),
              onPressed: () => ref
                  .read(callControllerProvider.notifier)
                  .start(widget.conversationId, video: false),
              icon: const Icon(Icons.call),
            ),
            IconButton(
              tooltip: l10n.t('call_video'),
              onPressed: () => ref
                  .read(callControllerProvider.notifier)
                  .start(widget.conversationId, video: true),
              icon: const Icon(Icons.videocam),
            ),
          ],
          IconButton(
            tooltip: l10n.t('chat_pinned'),
            onPressed: () => unawaited(_showPinnedSheet()),
            icon: pinnedCount > 0
                ? Badge(
                    label: Text('$pinnedCount'),
                    child: const Icon(Icons.push_pin_outlined),
                  )
                : const Icon(Icons.push_pin_outlined),
          ),
          IconButton(
            tooltip: l10n.t('chat_more'),
            onPressed: () => unawaited(
              _showConversationMenuSheet(
                detailValue: detailValue,
                directPeer: directPeer,
                isBlockedByMe: isBlockedByMe,
              ),
            ),
            icon: const Icon(Icons.more_vert),
          ),
        ],
      ),
      body: Column(
        children: [
          // Banner ghim (NC Ưu tiên 2): hiện số tin ghim + tin ghim mới nhất.
          if (pinnedValue != null && pinnedValue.pinned.isNotEmpty)
            Material(
              color: Theme.of(context).colorScheme.surfaceContainerHighest,
              child: InkWell(
                onTap: () => unawaited(_showPinnedSheet()),
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
                  child: Row(
                    children: [
                      const Icon(Icons.push_pin, size: 16),
                      const SizedBox(width: 6),
                      Expanded(
                        child: Row(
                          children: [
                            Text(
                              '${l10n.t('chat_pinned_count', {'count': '${pinnedValue.pinned.length}'})}: ',
                              style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600),
                            ),
                            Expanded(
                              child: pinnedValue.pinned.first.message.isDeleted
                                  ? Text(
                                      l10n.t('chat_recalled'),
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(fontSize: 12),
                                    )
                                  : _EncryptedPreviewInline(
                                      conversationId: widget.conversationId,
                                      rawContent: pinnedValue.pinned.first.message.content,
                                      isEncrypted: pinnedValue.pinned.first.message.isEncrypted,
                                      fallbackLabel: l10n.t('chat_image'),
                                      style: const TextStyle(fontSize: 12),
                                    ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          if (e2eeState.status == E2eeStatus.needsSetup ||
              e2eeState.status == E2eeStatus.needsUnlock)
            Container(
              color: colors.secondaryContainer.withValues(alpha: 0.7),
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
              child: Row(
                children: [
                  Icon(Icons.lock_outline, size: 16, color: colors.onSecondaryContainer),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      l10n.t('e2ee_unlock_required'),
                      style: TextStyle(fontSize: 12, color: colors.onSecondaryContainer),
                    ),
                  ),
                  const SizedBox(width: 8),
                  FilledButton.tonal(
                    onPressed: currentUserId.isEmpty
                        ? null
                        : () => unawaited(
                              showE2eePinDialog(
                                context,
                                userId: currentUserId,
                                isSetup: e2eeState.status == E2eeStatus.needsSetup,
                              ),
                            ),
                    style: FilledButton.styleFrom(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                      minimumSize: const Size(0, 30),
                      tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                    ),
                    child: Text(
                      l10n.t('e2ee_unlock_btn'),
                      style: const TextStyle(fontSize: 12),
                    ),
                  ),
                ],
              ),
            ),
          if (_contextMessages != null)
            Container(
              color: Colors.amber.withValues(alpha: 0.15),
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      l10n.t('chat_context_banner'),
                      style: const TextStyle(fontSize: 12),
                    ),
                  ),
                  TextButton(
                    onPressed: () => setState(() {
                      _contextMessages = null;
                      _highlightTerm = null;
                      _highlightMessageId = null;
                    }),
                    child: Text(l10n.t('chat_context_latest')),
                  ),
                ],
              ),
            ),
          Expanded(
            child: messages.when(
              skipLoadingOnRefresh: true,
              data: (history) {
                final merged = <String, ChatMessage>{
                  for (final message in _contextMessages ?? [..._olderMessages, ...history.messages])
                    message.id: message,
                }.values.toList(growable: false)
                  ..sort((first, second) => first.createdAt.compareTo(second.createdAt));
                final canLoad = _contextMessages == null &&
                    (_olderMessages.isEmpty ? history.hasMore : _olderHasMore);

                ChatMessage? lastOwnCandidate;
                for (final message in merged) {
                  if (message.senderId == currentUserId) {
                    lastOwnCandidate = message;
                  }
                }
                final lastOwnMessage = lastOwnCandidate;
                final readLabel = _readLabel(
                  l10n,
                  detailValue,
                  currentUserId,
                  lastOwnMessage,
                );

                return merged.isEmpty
                    ? EmptyState(
                        message: l10n.t('chat_no_messages'),
                        icon: Icons.forum_outlined,
                      )
                    : _MessageList(
                        messages: merged,
                        currentUserId: currentUserId,
                        membersById: detailValue == null
                            ? const <String, ConversationPeer>{}
                            : {
                                for (final member in detailValue.members)
                                  member.userId: member,
                              },
                        lastOwnMessageId: lastOwnMessage?.id,
                        readLabel: readLabel,
                        hasMore: canLoad,
                        loadingOlder: _loadingOlder,
                        onLoadOlder: () => _loadOlder(history),
                        pinnedMessageIds: {
                          for (final item in ref
                                  .watch(pinnedMessagesProvider(widget.conversationId))
                                  .asData
                                  ?.value
                                  .pinned ??
                              const <PinnedMessage>[])
                            item.message.id,
                        },
                        onLongPress: (message) => unawaited(_showMessageActions(message)),
                        onReact: (message, reaction) => unawaited(_react(message, reaction)),
                        highlightMessageId: _highlightMessageId,
                        highlightTerm: _highlightTerm,
                        targetMessageKey: _targetMessageKey,
                        contextMode: _contextMessages != null,
                      );
              },
              loading: () => const Center(child: CircularProgressIndicator()),
              error: (error, _) => ErrorState(
                message: l10n.error(error is ApiException ? error.code : 'INTERNAL_ERROR'),
                retryLabel: l10n.t('common_retry'),
                onRetry: () => ref.invalidate(messagesProvider(widget.conversationId)),
              ),
            ),
          ),
          if (isBlocked)
            DecoratedBox(
              decoration: BoxDecoration(
                color: colors.surfaceContainerLow,
                border: Border(top: BorderSide(color: colors.outlineVariant)),
              ),
              child: SafeArea(
                top: false,
                child: Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
                  child: Row(
                    children: [
                      Icon(
                        Icons.block_outlined,
                        size: 18,
                        color: isBlockedByMe ? colors.error : colors.onSurfaceVariant,
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          isBlockedByMe
                              ? l10n.t('chat_blocked_by_me', {
                                  'name': directPeer?.displayName ?? title,
                                })
                              : l10n.t('chat_blocked_by_peer'),
                          style: TextStyle(
                            fontSize: 12.5,
                            color: colors.onSurfaceVariant,
                          ),
                        ),
                      ),
                      if (isBlockedByMe)
                        if (directPeer case final peer?) ...[
                          const SizedBox(width: 8),
                          OutlinedButton(
                            onPressed: () => unawaited(_unblockPeer(peer)),
                            child: Text(l10n.t('block_unblock')),
                          ),
                        ],
                    ],
                  ),
                ),
              ),
            )
          else
            DecoratedBox(
              decoration: BoxDecoration(
                color: colors.surface,
                border: Border(top: BorderSide(color: colors.outlineVariant)),
              ),
            child: SafeArea(
              top: false,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(10, 6, 10, 10),
                child: Column(
                children: [
                  if (_replyTo != null || _editing != null)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 4),
                      child: Row(
                        children: [
                          Icon(
                            _editing != null ? Icons.edit_outlined : Icons.reply,
                            size: 16,
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: _editing != null
                                ? Text(
                                    l10n.t('chat_editing'),
                                    maxLines: 1,
                                    overflow: TextOverflow.ellipsis,
                                    style: const TextStyle(fontSize: 12),
                                  )
                                : Row(
                                    children: [
                                      Text(
                                        '${l10n.t('chat_reply_to')}: ',
                                        style: const TextStyle(
                                          fontSize: 12,
                                          fontWeight: FontWeight.w600,
                                        ),
                                      ),
                                      Expanded(
                                        child: _EncryptedPreviewInline(
                                          conversationId: widget.conversationId,
                                          rawContent: _replyTo?.content,
                                          isEncrypted: _replyTo?.isEncrypted ?? false,
                                          fallbackLabel: l10n.t('chat_image'),
                                          style: const TextStyle(fontSize: 12),
                                        ),
                                      ),
                                    ],
                                  ),
                          ),
                          IconButton(
                            visualDensity: VisualDensity.compact,
                            icon: const Icon(Icons.close, size: 16),
                            onPressed: _clearComposerAction,
                          ),
                        ],
                      ),
                    ),
                  // "Đang nhập" ngay trên khung nhập; giữ chiều cao cố định để không giật layout.
                  SizedBox(
                    height: 20,
                    child: Align(
                      alignment: Alignment.centerLeft,
                      child: Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 8),
                        child: Text(
                          typingText,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 11,
                            color: Theme.of(context).colorScheme.onSurfaceVariant,
                          ),
                        ),
                      ),
                    ),
                  ),
                  if (_uploading)
                    Align(
                      alignment: Alignment.centerLeft,
                      child: Padding(
                        padding: const EdgeInsets.only(bottom: 4),
                        child: Text(
                          l10n.t('chat_uploading'),
                          style: TextStyle(
                            fontSize: 11,
                            color: Theme.of(context).colorScheme.onSurfaceVariant,
                          ),
                        ),
                      ),
                    ),
                  if (_pendingAttachment case final pending?)
                    Align(
                      alignment: Alignment.centerLeft,
                      child: Padding(
                        padding: const EdgeInsets.only(bottom: 6),
                        child: Stack(
                          children: [
                            if (pending.previewBytes != null)
                              ClipRRect(
                                borderRadius: BorderRadius.circular(10),
                                child: Image.memory(
                                  pending.previewBytes!,
                                  width: 64,
                                  height: 64,
                                  fit: BoxFit.cover,
                                ),
                              )
                            else
                              Container(
                                constraints: const BoxConstraints(maxWidth: 240),
                                padding: const EdgeInsets.fromLTRB(10, 8, 28, 8),
                                decoration: BoxDecoration(
                                  color: colors.surfaceContainerHighest,
                                  borderRadius: BorderRadius.circular(10),
                                  border: Border.all(color: colors.outlineVariant),
                                ),
                                child: Row(
                                  mainAxisSize: MainAxisSize.min,
                                  children: [
                                    Icon(
                                      pending.resourceType == 'Video'
                                          ? Icons.videocam_outlined
                                          : Icons.insert_drive_file_outlined,
                                      size: 20,
                                      color: colors.primary,
                                    ),
                                    const SizedBox(width: 8),
                                    Flexible(
                                      child: Column(
                                        crossAxisAlignment: CrossAxisAlignment.start,
                                        mainAxisSize: MainAxisSize.min,
                                        children: [
                                          Text(
                                            pending.fileName,
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                            style: const TextStyle(
                                              fontSize: 12.5,
                                              fontWeight: FontWeight.w600,
                                            ),
                                          ),
                                          Text(
                                            MediaService.formatFileSize(pending.sizeBytes),
                                            style: TextStyle(
                                              fontSize: 11,
                                              color: colors.onSurfaceVariant,
                                            ),
                                          ),
                                        ],
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            Positioned(
                              top: 0,
                              right: 0,
                              child: GestureDetector(
                                onTap: _sending
                                    ? null
                                    : () => setState(() => _pendingAttachment = null),
                                child: Container(
                                  padding: const EdgeInsets.all(2),
                                  decoration: const BoxDecoration(
                                    color: Colors.black54,
                                    shape: BoxShape.circle,
                                  ),
                                  child: const Icon(Icons.close, size: 14, color: Colors.white),
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.end,
                    children: [
                      IconButton(
                        onPressed: _sending || _editing != null ? null : _pickAttachment,
                        icon: const Icon(Icons.attach_file),
                        tooltip: l10n.t('chat_add_image'),
                      ),
                      Expanded(
                        child: TextField(
                          controller: _controller,
                          minLines: 1,
                          maxLines: 4,
                          textInputAction: TextInputAction.send,
                          onChanged: (_) => _notifyTyping(),
                          onSubmitted: (_) => _send(),
                          decoration: InputDecoration(
                            hintText: _editing != null
                                ? l10n.t('chat_edit_placeholder')
                                : l10n.t('chat_placeholder'),
                            contentPadding:
                                const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      IconButton.filled(
                        onPressed: _sending ? null : _send,
                        icon: _sending
                            ? const SizedBox(
                                height: 18,
                                width: 18,
                                child: CircularProgressIndicator(strokeWidth: 2),
                              )
                            : Icon(_editing != null ? Icons.check : Icons.send),
                        tooltip: _editing != null ? l10n.t('chat_save') : l10n.t('chat_send'),
                      ),
                    ],
                  ),
                ],
              ),
            ),
          ),
          ),
        ],
      ),
    );
  }

  Future<void> _showConversationMenuSheet({
    required ConversationDetail? detailValue,
    required ConversationPeer? directPeer,
    required bool isBlockedByMe,
  }) async {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final e2eeState = ref.read(e2eeControllerProvider);
    final currentUserId = ref.read(sessionControllerProvider).user?.id ?? '';
    final isMuted = detailValue?.isMuted ?? false;

    await showModalBottomSheet<void>(
      context: context,
      useSafeArea: true,
      builder: (sheetContext) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.symmetric(vertical: 10),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 4, 16, 4),
                child: Text(
                  l10n.t('chat_menu_content'),
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                    color: colors.onSurfaceVariant,
                  ),
                ),
              ),
              ListTile(
                leading: const Icon(Icons.photo_library_outlined),
                title: Text(l10n.t('chat_shared_media')),
                onTap: () {
                  Navigator.pop(sheetContext);
                  unawaited(
                    showConversationMediaSheet(
                      context,
                      conversationId: widget.conversationId,
                    ),
                  );
                },
              ),
              ListTile(
                leading: const Icon(Icons.search),
                title: Text(l10n.t('chat_search_in_conversation')),
                onTap: () {
                  Navigator.pop(sheetContext);
                  unawaited(_openSearch());
                },
              ),
              ListTile(
                leading: Icon(Icons.auto_awesome, color: colors.primary),
                title: Text(l10n.t('ai_summarize_btn')),
                onTap: () {
                  Navigator.pop(sheetContext);
                  unawaited(_openAiSummarize());
                },
              ),
              const Divider(height: 12),
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 4, 16, 4),
                child: Text(
                  l10n.t('chat_menu_settings'),
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                    color: colors.onSurfaceVariant,
                  ),
                ),
              ),
              if (detailValue?.isGroup == true)
                ListTile(
                  leading: const Icon(Icons.group_outlined),
                  title: Text(l10n.t('chat_group_info')),
                  onTap: () {
                    Navigator.pop(sheetContext);
                    unawaited(_openGroupInfo());
                  },
                ),
              ListTile(
                leading: Icon(
                  Icons.verified_user_outlined,
                  color: e2eeState.isReady ? const Color(0xFF059669) : colors.primary,
                ),
                title: Text(l10n.t('e2ee_badge')),
                trailing: Chip(
                  label: Text(
                    e2eeState.isReady
                        ? l10n.t('chat_e2ee_on_badge')
                        : l10n.t('e2ee_unlock_btn'),
                    style: const TextStyle(fontSize: 11.5),
                  ),
                ),
                onTap: () {
                  Navigator.pop(sheetContext);
                  if (e2eeState.isReady) {
                    unawaited(
                      showE2eeSafetySheet(
                        context,
                        conversationId: widget.conversationId,
                      ),
                    );
                  } else if (currentUserId.isNotEmpty) {
                    unawaited(
                      showE2eePinDialog(
                        context,
                        userId: currentUserId,
                        isSetup: e2eeState.status == E2eeStatus.needsSetup,
                      ),
                    );
                  }
                },
              ),
              ListTile(
                leading: Icon(
                  isMuted ? Icons.notifications_off_outlined : Icons.notifications_outlined,
                ),
                title: Text(l10n.t('chat_notifications')),
                trailing: Text(
                  isMuted
                      ? l10n.t('chat_notifications_muted')
                      : l10n.t('chat_notifications_on'),
                  style: TextStyle(fontSize: 12.5, color: colors.onSurfaceVariant),
                ),
                onTap: () {
                  Navigator.pop(sheetContext);
                  unawaited(_showMuteSheet());
                },
              ),
              if (directPeer != null)
                ListTile(
                  leading: Icon(
                    isBlockedByMe ? Icons.check_circle_outline : Icons.block,
                    color: isBlockedByMe ? colors.primary : colors.error,
                  ),
                  title: Text(
                    isBlockedByMe ? l10n.t('block_unblock') : l10n.t('block_action'),
                    style: TextStyle(
                      color: isBlockedByMe ? colors.primary : colors.error,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  onTap: () {
                    Navigator.pop(sheetContext);
                    if (isBlockedByMe) {
                      unawaited(_unblockPeer(directPeer));
                    } else {
                      unawaited(_blockPeer(directPeer));
                    }
                  },
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _MessageList extends StatelessWidget {
  const _MessageList({
    required this.messages,
    required this.currentUserId,
    required this.membersById,
    required this.hasMore,
    required this.loadingOlder,
    required this.onLoadOlder,
    required this.pinnedMessageIds,
    required this.onLongPress,
    required this.onReact,
    required this.highlightMessageId,
    required this.highlightTerm,
    required this.targetMessageKey,
    required this.contextMode,
    this.lastOwnMessageId,
    this.readLabel,
  });

  final List<ChatMessage> messages;
  final String currentUserId;
  final Map<String, ConversationPeer> membersById;
  final bool hasMore;
  final bool loadingOlder;
  final VoidCallback onLoadOlder;
  final Set<String> pinnedMessageIds;
  final ValueChanged<ChatMessage> onLongPress;
  final void Function(ChatMessage message, String reaction) onReact;
  final String? highlightMessageId;
  final String? highlightTerm;
  final GlobalKey targetMessageKey;
  final bool contextMode;
  final String? lastOwnMessageId;
  final String? readLabel;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final reversed = messages.reversed.toList(growable: false);
    final itemCount = reversed.length + (hasMore ? 1 : 0);

    Widget buildMessage(int index) {
      final message = reversed[index];
      final prev = index + 1 < reversed.length ? reversed[index + 1] : null;
      final isFirstInGroup = prev == null ||
          prev.senderId != message.senderId ||
          prev.type == 'System' ||
          message.createdAt.difference(prev.createdAt).inMinutes >= 5;
      final isMine = message.senderId == currentUserId;
      final sender = membersById[message.senderId];
      final isTarget = message.id == highlightMessageId;
      return _MessageBubble(
        key: isTarget ? targetMessageKey : null,
        message: message,
        isMine: isMine,
        isPinned: pinnedMessageIds.contains(message.id),
        senderName: !isMine && isFirstInGroup ? (sender?.displayName ?? '') : '',
        senderAvatarUrl: sender?.avatarUrl,
        showAvatar: !isMine && isFirstInGroup && message.type != 'System',
        reserveAvatarSpace: !isMine && message.type != 'System',
        statusLabel: message.id == lastOwnMessageId ? readLabel : null,
        highlightTerm: highlightTerm,
        onLongPress: () => onLongPress(message),
        onReact: (reaction) => onReact(message, reaction),
      );
    }

    // Chế độ ngữ cảnh chỉ có ~31 tin: dựng hết để `GlobalKey` của tin đích tồn tại
    // và `Scrollable.ensureVisible` cuộn tới được (ListView.builder chỉ dựng item đang thấy).
    if (contextMode) {
      return ListView(
        reverse: true,
        padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
        children: [for (var i = 0; i < reversed.length; i++) buildMessage(i)],
      );
    }

    return ListView.builder(
      reverse: true,
      padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
      itemCount: itemCount,
      itemBuilder: (context, index) {
        if (index == reversed.length) {
          return Center(
            child: loadingOlder
                ? const Padding(
                    padding: EdgeInsets.all(8),
                    child: SizedBox(
                      height: 18,
                      width: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    ),
                  )
                : TextButton(
                    onPressed: onLoadOlder,
                    child: Text(l10n.t('chat_load_older')),
                  ),
          );
        }

        return buildMessage(index);
      },
    );
  }
}

class _MessageBubble extends ConsumerWidget {
  const _MessageBubble({
    super.key,
    required this.message,
    required this.isMine,
    required this.isPinned,
    required this.senderName,
    required this.showAvatar,
    required this.reserveAvatarSpace,
    required this.onLongPress,
    required this.onReact,
    this.senderAvatarUrl,
    this.statusLabel,
    this.highlightTerm,
  });

  final ChatMessage message;
  final bool isMine;
  final bool isPinned;
  final String senderName;
  final String? senderAvatarUrl;
  final bool showAvatar;
  final bool reserveAvatarSpace;
  final VoidCallback onLongPress;
  final ValueChanged<String> onReact;
  final String? statusLabel;
  final String? highlightTerm;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    ref.watch(e2eeControllerProvider.select((s) => s.keyRevision));
    final isDark = Theme.of(context).brightness == Brightness.dark;
    final bubbleColor = isMine
        ? (isDark ? const Color(0xFF0EA5E9) : const Color(0xFF0284C7))
        : (isDark ? const Color(0xFF1A2234) : Colors.white);
    final textColor = isMine ? Colors.white : colors.onSurface;
    final time = MaterialLocalizations.of(context).formatTimeOfDay(
      TimeOfDay.fromDateTime(message.createdAt),
      alwaysUse24HourFormat: MediaQuery.alwaysUse24HourFormatOf(context),
    );
    final maxWidth = MediaQuery.sizeOf(context).width * 0.74;

    final bubbleBody = Column(
      crossAxisAlignment: isMine ? CrossAxisAlignment.end : CrossAxisAlignment.start,
      children: [
        GestureDetector(
          onLongPress: onLongPress,
          child: Container(
            constraints: BoxConstraints(maxWidth: maxWidth),
            margin: const EdgeInsets.symmetric(vertical: 3),
            padding: const EdgeInsets.fromLTRB(12, 8, 12, 6),
            decoration: BoxDecoration(
              color: bubbleColor,
              border: isMine ? null : Border.all(color: colors.outlineVariant),
              borderRadius: BorderRadius.only(
                topLeft: const Radius.circular(16),
                topRight: const Radius.circular(16),
                bottomLeft: Radius.circular(isMine ? 16 : 4),
                bottomRight: Radius.circular(isMine ? 4 : 16),
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (senderName.isNotEmpty)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 2),
                    child: Text(
                      senderName,
                      style: TextStyle(
                        fontSize: 11.5,
                        fontWeight: FontWeight.w700,
                        color: isMine ? colors.onPrimaryContainer : colors.primary,
                      ),
                    ),
                  ),
                  if (message.replyTo != null)
                    _QuoteBlock(
                      conversationId: message.conversationId,
                      quote: message.replyTo!,
                      isMine: isMine,
                    ),
                  if (message.forwardedFrom != null)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 4),
                      child: Row(
                        children: [
                          Icon(
                            Icons.forward,
                            size: 12,
                            color: textColor.withValues(alpha: 0.7),
                          ),
                          const SizedBox(width: 4),
                          Flexible(
                            child: Text(
                              '${l10n.t('chat_forwarded_from')} '
                              '${message.forwardedFrom!.senderDisplayName}',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: TextStyle(
                                fontSize: 11,
                                fontStyle: FontStyle.italic,
                                color: textColor.withValues(alpha: 0.75),
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                  if (message.isDeleted)
                    Text(
                      l10n.t('chat_recalled'),
                      style: TextStyle(
                        color: textColor.withValues(alpha: 0.7),
                        fontStyle: FontStyle.italic,
                        fontSize: 14,
                      ),
                    )
                  else ...[
                    if (message.attachments.isNotEmpty) ...[
                      for (final attachment in message.attachments)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 4),
                          child: attachment.isEncrypted
                              ? _EncryptedAttachmentTile(
                                  conversationId: message.conversationId,
                                  attachment: attachment,
                                  rawMessageContent: message.content,
                                  isMine: isMine,
                                )
                              : attachment.isVideo
                                  ? VideoAttachmentCard(
                                      url: attachment.url,
                                      thumbnailUrl: attachment.thumbnailUrl,
                                      durationSeconds: attachment.durationSeconds,
                                      title: attachment.originalFilename,
                                      height: 165,
                                    )
                                  : attachment.isFile
                                      ? FileAttachmentCard(
                                          url: attachment.url,
                                          fileName: attachment.originalFilename,
                                          sizeBytes: attachment.sizeBytes,
                                          isMine: isMine,
                                        )
                                      : GestureDetector(
                                          onTap: () {
                                            final imgs = message.attachments
                                                .where((item) => item.isImage && !item.isEncrypted)
                                                .map((item) => item.url)
                                                .toList(growable: false);
                                            final idx = imgs.indexOf(attachment.url);
                                            unawaited(
                                              showImageLightbox(
                                                context,
                                                urls: imgs,
                                                initialIndex: idx < 0 ? 0 : idx,
                                              ),
                                            );
                                          },
                                          child: ClipRRect(
                                            borderRadius: BorderRadius.circular(10),
                                            child: Image.network(
                                              AppConfig.resolveMediaUrl(attachment.url),
                                              width: double.infinity,
                                              height: 160,
                                              fit: BoxFit.cover,
                                              errorBuilder: (_, _, _) => Container(
                                                height: 80,
                                                alignment: Alignment.center,
                                                color: colors.surfaceContainerHighest,
                                                child: Icon(
                                                  Icons.broken_image_outlined,
                                                  color: colors.outline,
                                                ),
                                              ),
                                            ),
                                          ),
                                        ),
                        ),
                    ],
                    if (message.content != null)
                      message.type == 'Call'
                          ? Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Row(
                                  mainAxisSize: MainAxisSize.min,
                                  children: [
                                    Icon(
                                      message.content!.startsWith('call:Video:')
                                          ? Icons.videocam
                                          : Icons.call,
                                      size: 16,
                                      color: textColor,
                                    ),
                                    const SizedBox(width: 6),
                                    Flexible(
                                      child: Text(
                                        formatCallMessage(message.content, l10n),
                                        style: TextStyle(color: textColor, fontSize: 15),
                                      ),
                                    ),
                                  ],
                                ),
                                if (message.callId != null &&
                                    message.callId!.isNotEmpty &&
                                    message.content!.endsWith(':Completed'))
                                  Padding(
                                    padding: const EdgeInsets.only(top: 6),
                                    child: InkWell(
                                      borderRadius: BorderRadius.circular(999),
                                      onTap: () => unawaited(
                                        showCallRecordingsSheet(
                                          context,
                                          callId: message.callId!,
                                        ),
                                      ),
                                      child: Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 10,
                                          vertical: 4,
                                        ),
                                        decoration: BoxDecoration(
                                          color: isMine
                                              ? Colors.white.withValues(alpha: 0.16)
                                              : colors.surfaceContainerHighest,
                                          borderRadius: BorderRadius.circular(999),
                                        ),
                                        child: Row(
                                          mainAxisSize: MainAxisSize.min,
                                          children: [
                                            Icon(
                                              Icons.graphic_eq_rounded,
                                              size: 14,
                                              color: textColor,
                                            ),
                                            const SizedBox(width: 5),
                                            Text(
                                              l10n.t('call_recordings_button'),
                                              style: TextStyle(
                                                fontSize: 12,
                                                fontWeight: FontWeight.w600,
                                                color: textColor,
                                              ),
                                            ),
                                          ],
                                        ),
                                      ),
                                    ),
                                  ),
                              ],
                            )
                          : _EncryptedMessageText(
                              conversationId: message.conversationId,
                              rawContent: message.content!,
                              isEncrypted: message.isEncrypted,
                              textColor: textColor,
                              highlightTerm: highlightTerm,
                            ),
                  ],
                  const SizedBox(height: 3),
                  Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      if (isPinned)
                        Padding(
                          padding: const EdgeInsets.only(right: 4),
                          child: Icon(
                            Icons.push_pin,
                            size: 11,
                            color: textColor.withValues(alpha: 0.7),
                          ),
                        ),
                      Text(
                        message.editedAt != null && !message.isDeleted
                            ? '$time · ${l10n.t('chat_edited')}'
                            : time,
                        style: TextStyle(
                          fontSize: 10,
                          color: textColor.withValues(alpha: 0.7),
                        ),
                      ),
                    ],
                  ),
                  if (statusLabel != null)
                    Text(
                      statusLabel!,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 10,
                        color: textColor.withValues(alpha: 0.8),
                      ),
                    ),
                ],
              ),
            ),
          ),
          if (!message.isDeleted && message.reactions.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(bottom: 2),
              child: Wrap(
                spacing: 4,
                children: [
                  for (final reaction in message.reactions)
                    InkWell(
                      borderRadius: BorderRadius.circular(12),
                      onTap: () => onReact(reaction.reaction),
                      child: Container(
                        padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
                        decoration: BoxDecoration(
                          borderRadius: BorderRadius.circular(12),
                          color: reaction.reactedByMe
                              ? colors.primaryContainer
                              : colors.surfaceContainerHighest,
                          border: Border.all(
                            color: reaction.reactedByMe ? colors.primary : colors.outlineVariant,
                          ),
                        ),
                        child: Text(
                          '${reaction.emoji} ${reaction.count}',
                          style: const TextStyle(fontSize: 11),
                        ),
                      ),
                    ),
                ],
              ),
            ),
        ],
      );

    if (!reserveAvatarSpace) {
      return Align(
        alignment: isMine ? Alignment.centerRight : Alignment.centerLeft,
        child: bubbleBody,
      );
    }

    return Padding(
      padding: EdgeInsets.only(top: showAvatar ? 4 : 0),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 34,
            child: showAvatar
                ? Padding(
                    padding: const EdgeInsets.only(top: 3),
                    child: GestureDetector(
                      onTap: () => context.push('/users/${message.senderId}'),
                      child: AppAvatar(
                        name: senderName,
                        url: senderAvatarUrl,
                        radius: 14,
                      ),
                    ),
                  )
                : const SizedBox.shrink(),
          ),
          Flexible(child: bubbleBody),
        ],
      ),
    );
  }
}

/// Khối trích dẫn tin được phản hồi trong bong bóng.
class _QuoteBlock extends ConsumerWidget {
  const _QuoteBlock({
    required this.conversationId,
    required this.quote,
    required this.isMine,
  });

  final String conversationId;
  final MessageQuote quote;
  final bool isMine;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final textColor = isMine ? Colors.white : colors.onSurface;

    return Container(
      margin: const EdgeInsets.only(bottom: 4),
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
      decoration: BoxDecoration(
        border: Border(
          left: BorderSide(color: isMine ? Colors.white70 : colors.primary, width: 2),
        ),
        color: isMine ? Colors.white.withValues(alpha: 0.14) : textColor.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(6),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            quote.senderDisplayName,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              fontSize: 11,
              fontWeight: FontWeight.w700,
              color: textColor,
            ),
          ),
          if (quote.isDeleted)
            Text(
              l10n.t('chat_recalled'),
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(
                fontSize: 11,
                color: textColor.withValues(alpha: 0.8),
              ),
            )
          else
            _EncryptedPreviewInline(
              conversationId: conversationId,
              rawContent: quote.contentPreview,
              isEncrypted: quote.isEncrypted,
              fallbackLabel: l10n.t('chat_image'),
              maxLines: 2,
              style: TextStyle(
                fontSize: 11,
                color: textColor.withValues(alpha: 0.8),
              ),
            ),
        ],
      ),
    );
  }
}

class _EncryptedPreviewInline extends ConsumerStatefulWidget {
  const _EncryptedPreviewInline({
    required this.conversationId,
    required this.rawContent,
    required this.isEncrypted,
    required this.fallbackLabel,
    this.maxLines = 1,
    this.style,
  });

  final String conversationId;
  final String? rawContent;
  final bool isEncrypted;
  final String fallbackLabel;
  final int maxLines;
  final TextStyle? style;

  @override
  ConsumerState<_EncryptedPreviewInline> createState() =>
      _EncryptedPreviewInlineState();
}

class _EncryptedPreviewInlineState extends ConsumerState<_EncryptedPreviewInline> {
  String? _resolved;
  bool _failed = false;
  int _lastRev = -1;

  bool get _needsDecrypt =>
      widget.rawContent != null &&
      widget.rawContent!.isNotEmpty &&
      (widget.isEncrypted || E2eeCrypto.parseE2eeEnvelope(widget.rawContent) != null);

  @override
  void initState() {
    super.initState();
    _resolve();
  }

  @override
  void didUpdateWidget(covariant _EncryptedPreviewInline oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.rawContent != widget.rawContent ||
        oldWidget.conversationId != widget.conversationId) {
      _resolved = null;
      _failed = false;
      _resolve();
    }
  }

  Future<void> _resolve() async {
    if (!_needsDecrypt) return;
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final cached = e2ee.getCachedDecrypted(widget.conversationId, widget.rawContent);
    if (cached != null) {
      if (mounted) {
        setState(() {
          _failed = cached.failed;
          _resolved = cached.text;
        });
      }
      return;
    }

    final result = await e2ee.decryptMessageContent(
      widget.conversationId,
      widget.rawContent,
      isEncryptedHint: true,
    );
    if (!mounted) return;
    setState(() {
      _failed = result.failed;
      _resolved = result.text;
    });
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final rev = ref.watch(e2eeControllerProvider.select((s) => s.keyRevision));
    if (_lastRev != rev) {
      _lastRev = rev;
      if (_needsDecrypt && _resolved == null) {
        Future.microtask(_resolve);
      }
    }

    String display;
    if (!_needsDecrypt) {
      display = widget.rawContent?.trim().isNotEmpty == true
          ? widget.rawContent!.trim()
          : widget.fallbackLabel;
    } else if (_failed) {
      display = l10n.t('e2ee_encrypted_preview');
    } else if (_resolved != null && _resolved!.trim().isNotEmpty) {
      display = _resolved!.trim();
    } else {
      display = l10n.t('e2ee_encrypted_preview');
    }

    return Text(
      display,
      maxLines: widget.maxLines,
      overflow: TextOverflow.ellipsis,
      style: widget.style,
    );
  }
}

class _EncryptedMessageText extends ConsumerStatefulWidget {
  const _EncryptedMessageText({
    required this.conversationId,
    required this.rawContent,
    required this.isEncrypted,
    required this.textColor,
    this.highlightTerm,
  });

  final String conversationId;
  final String rawContent;
  final bool isEncrypted;
  final Color textColor;
  final String? highlightTerm;

  @override
  ConsumerState<_EncryptedMessageText> createState() =>
      _EncryptedMessageTextState();
}

class _EncryptedMessageTextState extends ConsumerState<_EncryptedMessageText> {
  DecryptedMessageResult? _result;
  int _lastRev = -1;

  bool get _needsDecrypt =>
      widget.isEncrypted || E2eeCrypto.parseE2eeEnvelope(widget.rawContent) != null;

  @override
  void initState() {
    super.initState();
    _resolve();
  }

  @override
  void didUpdateWidget(covariant _EncryptedMessageText oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.rawContent != widget.rawContent ||
        oldWidget.conversationId != widget.conversationId) {
      _result = null;
      _resolve();
    }
  }

  Future<void> _resolve() async {
    if (!_needsDecrypt) return;
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final cached = e2ee.getCachedDecrypted(widget.conversationId, widget.rawContent);
    if (cached != null && !cached.failed) {
      if (mounted) setState(() => _result = cached);
      return;
    }

    final decrypted = await e2ee.decryptMessageContent(
      widget.conversationId,
      widget.rawContent,
      isEncryptedHint: true,
    );
    if (!mounted) return;
    setState(() => _result = decrypted);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final rev = ref.watch(e2eeControllerProvider.select((s) => s.keyRevision));
    if (_lastRev != rev) {
      _lastRev = rev;
      if (_needsDecrypt) {
        Future.microtask(_resolve);
      }
    }

    if (!_needsDecrypt) {
      return _buildHighlightedText(widget.rawContent);
    }

    final res = _result ??
        ref
            .read(e2eeControllerProvider.notifier)
            .getCachedDecrypted(widget.conversationId, widget.rawContent);

    if (res == null) {
      return Text(
        l10n.t('e2ee_decrypting'),
        style: TextStyle(
          color: widget.textColor.withValues(alpha: 0.72),
          fontStyle: FontStyle.italic,
          fontSize: 13.5,
        ),
      );
    }

    if (res.failed) {
      return Text(
        l10n.t('e2ee_cannot_decrypt'),
        style: TextStyle(
          color: widget.textColor.withValues(alpha: 0.78),
          fontStyle: FontStyle.italic,
          fontSize: 13.5,
        ),
      );
    }

    if (res.text.trim().isEmpty) {
      return const SizedBox.shrink();
    }

    return _buildHighlightedText(res.text);
  }

  Widget _buildHighlightedText(String content) {
    return Text.rich(
      TextSpan(
        children: [
          for (final segment in splitHighlight(content, widget.highlightTerm))
            TextSpan(
              text: segment.text,
              style: segment.match
                  ? const TextStyle(
                      backgroundColor: Color(0xFFFFE082),
                      color: Colors.black,
                      fontWeight: FontWeight.w600,
                    )
                  : null,
            ),
        ],
      ),
      style: TextStyle(color: widget.textColor, fontSize: 15),
    );
  }
}

class _EncryptedAttachmentTile extends ConsumerStatefulWidget {
  const _EncryptedAttachmentTile({
    required this.conversationId,
    required this.attachment,
    required this.rawMessageContent,
    required this.isMine,
  });

  final String conversationId;
  final MessageAttachment attachment;
  final String? rawMessageContent;
  final bool isMine;

  @override
  ConsumerState<_EncryptedAttachmentTile> createState() =>
      _EncryptedAttachmentTileState();
}

class _EncryptedAttachmentTileState extends ConsumerState<_EncryptedAttachmentTile> {
  File? _file;
  EncryptedAttachmentMeta? _meta;
  bool _loading = true;
  bool _failed = false;
  int _lastRev = -1;

  @override
  void initState() {
    super.initState();
    unawaited(_resolve());
  }

  @override
  void didUpdateWidget(covariant _EncryptedAttachmentTile oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.attachment.mediaId != widget.attachment.mediaId ||
        oldWidget.rawMessageContent != widget.rawMessageContent) {
      _file = null;
      _meta = null;
      _loading = true;
      _failed = false;
      unawaited(_resolve());
    }
  }

  Future<void> _resolve() async {
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final mediaId = widget.attachment.mediaId;
    if (mediaId == null || mediaId.isEmpty) {
      if (mounted) {
        setState(() {
          _loading = false;
          _failed = true;
        });
      }
      return;
    }

    var meta = e2ee.getAttachmentMeta(mediaId);
    if (meta == null && widget.rawMessageContent != null) {
      final dec = await e2ee.decryptMessageContent(
        widget.conversationId,
        widget.rawMessageContent,
        isEncryptedHint: true,
      );
      if (!dec.failed) {
        for (final item in dec.attachments) {
          if (item.mediaId == mediaId) {
            meta = item;
            break;
          }
        }
      }
    }

    if (meta == null) {
      if (mounted) {
        setState(() {
          _loading = false;
          _failed = true;
        });
      }
      return;
    }

    if (widget.attachment.isFile) {
      if (mounted) {
        setState(() {
          _meta = meta;
          _loading = false;
          _failed = false;
        });
      }
      return;
    }

    try {
      final file = await e2ee.resolveDecryptedMediaFile(
        mediaId: mediaId,
        url: widget.attachment.url,
        fallbackFileName: meta.name,
      );
      if (!mounted) return;
      setState(() {
        _meta = meta;
        _file = file;
        _loading = false;
        _failed = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _meta = meta;
        _loading = false;
        _failed = true;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final rev = ref.watch(e2eeControllerProvider.select((s) => s.keyRevision));
    if (_lastRev != rev) {
      _lastRev = rev;
      if (_failed) {
        Future.microtask(_resolve);
      }
    }

    final textColor = widget.isMine ? Colors.white : colors.onSurface;
    final subColor = widget.isMine ? Colors.white70 : colors.onSurfaceVariant;

    if (_loading) {
      return Container(
        height: 64,
        padding: const EdgeInsets.symmetric(horizontal: 12),
        decoration: BoxDecoration(
          color: widget.isMine
              ? Colors.white.withValues(alpha: 0.14)
              : colors.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(10),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            const SizedBox(
              width: 16,
              height: 16,
              child: CircularProgressIndicator(strokeWidth: 2),
            ),
            const SizedBox(width: 8),
            Text(
              l10n.t('e2ee_decrypting_media'),
              style: TextStyle(fontSize: 12.5, color: textColor),
            ),
          ],
        ),
      );
    }

    if (_failed) {
      return Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
        decoration: BoxDecoration(
          color: widget.isMine
              ? Colors.white.withValues(alpha: 0.14)
              : colors.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(10),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.lock_outline, size: 18, color: subColor),
            const SizedBox(width: 6),
            Flexible(
              child: Text(
                l10n.t('e2ee_cannot_decrypt_media'),
                style: TextStyle(fontSize: 12.5, color: subColor),
              ),
            ),
          ],
        ),
      );
    }

    final meta = _meta;
    if (widget.attachment.isFile) {
      return InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: () async {
          final resolvedMeta = meta;
          if (resolvedMeta == null) return;
          try {
            final file = _file ??
                await ref.read(e2eeControllerProvider.notifier).resolveDecryptedMediaFile(
                      mediaId: resolvedMeta.mediaId,
                      url: widget.attachment.url,
                      fallbackFileName: resolvedMeta.name,
                    );
            _file = file;
            if (!context.mounted) return;
            await openLocalMediaFile(context, file);
          } catch (_) {
            if (context.mounted) {
              ScaffoldMessenger.of(context).showSnackBar(
                SnackBar(content: Text(l10n.t('e2ee_cannot_decrypt_media'))),
              );
            }
          }
        },
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
          decoration: BoxDecoration(
            color: widget.isMine
                ? Colors.white.withValues(alpha: 0.14)
                : colors.surfaceContainerHighest,
            borderRadius: BorderRadius.circular(12),
            border: widget.isMine ? null : Border.all(color: colors.outlineVariant),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                Icons.insert_drive_file_outlined,
                size: 22,
                color: widget.isMine ? Colors.white : colors.primary,
              ),
              const SizedBox(width: 8),
              Flexible(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(
                      meta?.name ?? widget.attachment.originalFilename ?? l10n.t('chat_file'),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        color: textColor,
                      ),
                    ),
                    Text(
                      MediaService.formatFileSize(meta?.size ?? widget.attachment.sizeBytes),
                      style: TextStyle(fontSize: 11, color: subColor),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 6),
              Icon(Icons.download_outlined, size: 18, color: subColor),
            ],
          ),
        ),
      );
    }

    final file = _file!;
    if (widget.attachment.isVideo) {
      return GestureDetector(
        onTap: () => unawaited(
          showLocalVideoPlayerDialog(
            context,
            file: file,
            title: meta?.name ?? widget.attachment.originalFilename,
          ),
        ),
        child: ClipRRect(
          borderRadius: BorderRadius.circular(10),
          child: Container(
            width: double.infinity,
            height: 165,
            color: const Color(0xFF0F172A),
            child: const Center(
              child: Icon(Icons.play_circle_fill, color: Colors.white, size: 46),
            ),
          ),
        ),
      );
    }

    return GestureDetector(
      onTap: () => unawaited(
        showLocalImageLightbox(
          context,
          file: file,
          caption: meta?.name,
        ),
      ),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(10),
        child: Image.file(
          file,
          width: double.infinity,
          height: 160,
          fit: BoxFit.cover,
        ),
      ),
    );
  }
}
