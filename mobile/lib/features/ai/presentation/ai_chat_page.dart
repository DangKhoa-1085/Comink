import 'dart:io';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/i18n/locale_controller.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/widgets/states.dart';
import '../data/ai_service.dart';
import '../domain/ai_models.dart';

/// Màn hình trò chuyện với Trợ lý Comink AI (hỗ trợ đính kèm tệp ≤ 10 MB và lịch sử hội thoại).
class AiChatPage extends ConsumerStatefulWidget {
  const AiChatPage({super.key});

  @override
  ConsumerState<AiChatPage> createState() => _AiChatPageState();
}

class _AiChatPageState extends ConsumerState<AiChatPage> {
  final _inputController = TextEditingController();
  final _scrollController = ScrollController();

  String? _activeConversationId;
  List<AiMessage> _messages = const [];
  AiQuota? _quota;
  bool _loadingMessages = false;
  bool _sending = false;
  String? _pickedFileName;
  Uint8List? _pickedFileBytes;

  @override
  void initState() {
    super.initState();
    Future.microtask(_loadInitial);
  }

  @override
  void dispose() {
    _inputController.dispose();
    _scrollController.dispose();
    super.dispose();
  }

  Future<void> _loadInitial() async {
    try {
      final quota = await ref.read(aiServiceProvider).getQuota();
      if (mounted) {
        setState(() => _quota = quota);
      }
    } catch (_) {
      // Sẽ hiển thị lỗi khi gửi hoặc tải lại.
    }
  }

  Future<void> _selectConversation(AiConversationSummary conv) async {
    setState(() {
      _activeConversationId = conv.id;
      _loadingMessages = true;
    });
    try {
      final items = await ref.read(aiServiceProvider).getMessages(conv.id);
      if (!mounted) return;
      setState(() {
        _messages = items;
        _loadingMessages = false;
      });
      _scrollToBottom();
    } on ApiException catch (error) {
      if (!mounted) return;
      setState(() => _loadingMessages = false);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(AppLocalizations.of(context).error(error.code))),
      );
    }
  }

  void _startNewChat() {
    setState(() {
      _activeConversationId = null;
      _messages = const [];
      _pickedFileName = null;
      _pickedFileBytes = null;
    });
  }

  Future<void> _pickFile() async {
    final l10n = AppLocalizations.of(context);
    final file = await FilePicker.pickFile(
      type: FileType.custom,
      allowedExtensions: const ['txt', 'md', 'csv', 'json', 'pdf', 'docx', 'png', 'jpg', 'jpeg', 'webp'],
    );
    if (file == null || file.path == null || file.path!.isEmpty) return;

    final bytes = await File(file.path!).readAsBytes();
    if (bytes.length > AiService.maxAttachmentBytes) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(l10n.t('ai_file_too_large'))),
        );
      }
      return;
    }

    setState(() {
      _pickedFileName = file.name;
      _pickedFileBytes = bytes;
    });
  }

  Future<void> _send() async {
    final l10n = AppLocalizations.of(context);
    final text = _inputController.text.trim();
    if (_sending || (text.isEmpty && _pickedFileBytes == null)) return;

    final pendingFileName = _pickedFileName;
    final pendingFileBytes = _pickedFileBytes;

    setState(() {
      _sending = true;
      _pickedFileName = null;
      _pickedFileBytes = null;
    });
    _inputController.clear();

    try {
      final lang = ref.read(localeControllerProvider).languageCode;
      final res = await ref.read(aiServiceProvider).sendChat(
            conversationId: _activeConversationId,
            message: text.isNotEmpty ? text : (pendingFileName ?? ''),
            language: lang,
            fileName: pendingFileName,
            fileBytes: pendingFileBytes,
          );
      if (!mounted) return;
      setState(() {
        _activeConversationId = res.conversation.id;
        _messages = [..._messages, res.userMessage, res.assistantMessage];
        _quota = res.quota;
        _sending = false;
      });
      ref.invalidate(aiConversationsProvider);
      ref.invalidate(aiQuotaProvider);
      _scrollToBottom();
    } on ApiException catch (error) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        if (pendingFileBytes != null) {
          _pickedFileName = pendingFileName;
          _pickedFileBytes = pendingFileBytes;
        }
      });
      if (_inputController.text.isEmpty && text.isNotEmpty) {
        _inputController.text = text;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(l10n.error(error.code))),
      );
    }
  }

  void _scrollToBottom() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (_scrollController.hasClients) {
        _scrollController.animateTo(
          _scrollController.position.maxScrollExtent,
          duration: const Duration(milliseconds: 220),
          curve: Curves.easeOut,
        );
      }
    });
  }

  Future<void> _openHistorySheet() async {
    final l10n = AppLocalizations.of(context);
    ref.invalidate(aiConversationsProvider);

    await showModalBottomSheet<void>(
      context: context,
      useSafeArea: true,
      isScrollControlled: true,
      builder: (sheetContext) => Consumer(
        builder: (context, sheetRef, _) {
          final history = sheetRef.watch(aiConversationsProvider);
          final colors = Theme.of(context).colorScheme;
          return DraggableScrollableSheet(
            expand: false,
            initialChildSize: 0.6,
            maxChildSize: 0.9,
            builder: (_, scrollController) => Column(
              children: [
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 12, 8, 8),
                  child: Row(
                    children: [
                      const Icon(Icons.history),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          l10n.t('ai_history'),
                          style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
                        ),
                      ),
                      IconButton(
                        icon: const Icon(Icons.close),
                        onPressed: () => Navigator.pop(sheetContext),
                      ),
                    ],
                  ),
                ),
                const Divider(height: 1),
                Expanded(
                  child: history.when(
                    loading: () => const Center(child: CircularProgressIndicator()),
                    error: (error, _) => ErrorState(
                      message: l10n.error(error is ApiException ? error.code : 'INTERNAL_ERROR'),
                      retryLabel: l10n.t('common_retry'),
                      onRetry: () => sheetRef.invalidate(aiConversationsProvider),
                    ),
                    data: (items) {
                      if (items.isEmpty) {
                        return EmptyState(
                          icon: Icons.auto_awesome_outlined,
                          message: l10n.t('ai_history_empty'),
                        );
                      }
                      return ListView.separated(
                        controller: scrollController,
                        itemCount: items.length,
                        separatorBuilder: (_, _) => const Divider(height: 1),
                        itemBuilder: (_, index) {
                          final item = items[index];
                          final selected = item.id == _activeConversationId;
                          return ListTile(
                            selected: selected,
                            leading: Icon(
                              Icons.chat_bubble_outline,
                              color: selected ? colors.primary : colors.onSurfaceVariant,
                            ),
                            title: Text(
                              item.title.isEmpty ? l10n.t('ai_new_chat') : item.title,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                            ),
                            trailing: IconButton(
                              icon: Icon(Icons.delete_outline, color: colors.error),
                              onPressed: () async {
                                await sheetRef.read(aiServiceProvider).deleteConversation(item.id);
                                sheetRef.invalidate(aiConversationsProvider);
                                if (_activeConversationId == item.id && mounted) {
                                  _startNewChat();
                                }
                              },
                            ),
                            onTap: () {
                              Navigator.pop(sheetContext);
                              _selectConversation(item);
                            },
                          );
                        },
                      );
                    },
                  ),
                ),
              ],
            ),
          );
        },
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final quota = _quota;

    return Scaffold(
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              l10n.t('ai_title'),
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
            ),
            if (quota != null)
              Text(
                quota.isAvailable
                    ? l10n.t('ai_quota_left', {'count': '${quota.remainingToday}'})
                    : l10n.t('ai_unavailable'),
                style: TextStyle(
                  fontSize: 11.5,
                  color: quota.isAvailable ? colors.primary : colors.error,
                ),
              ),
          ],
        ),
        actions: [
          IconButton(
            tooltip: l10n.t('ai_history'),
            onPressed: _openHistorySheet,
            icon: const Icon(Icons.history),
          ),
          IconButton(
            tooltip: l10n.t('ai_new_chat'),
            onPressed: _startNewChat,
            icon: const Icon(Icons.add_comment_outlined),
          ),
        ],
      ),
      body: Column(
        children: [
          if (quota != null && !quota.isAvailable)
            Container(
              width: double.infinity,
              color: colors.errorContainer,
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 8),
              child: Text(
                l10n.t('ai_unavailable'),
                style: TextStyle(color: colors.onErrorContainer, fontSize: 12.5),
              ),
            ),
          Expanded(
            child: _loadingMessages
                ? const Center(child: CircularProgressIndicator())
                : _messages.isEmpty
                    ? Center(
                        child: Padding(
                          padding: const EdgeInsets.all(24),
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Container(
                                padding: const EdgeInsets.all(16),
                                decoration: BoxDecoration(
                                  color: colors.primaryContainer.withValues(alpha: 0.45),
                                  shape: BoxShape.circle,
                                ),
                                child: Icon(
                                  Icons.auto_awesome,
                                  size: 38,
                                  color: colors.primary,
                                ),
                              ),
                              const SizedBox(height: 14),
                              Text(
                                l10n.t('ai_welcome_title'),
                                textAlign: TextAlign.center,
                                style: const TextStyle(
                                  fontSize: 18,
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                              const SizedBox(height: 8),
                              Text(
                                l10n.t('ai_welcome_desc'),
                                textAlign: TextAlign.center,
                                style: TextStyle(color: colors.onSurfaceVariant),
                              ),
                            ],
                          ),
                        ),
                      )
                    : ListView.builder(
                        controller: _scrollController,
                        padding: const EdgeInsets.all(14),
                        itemCount: _messages.length + (_sending ? 1 : 0),
                        itemBuilder: (context, index) {
                          if (_sending && index == _messages.length) {
                            return const Align(
                              alignment: Alignment.centerLeft,
                              child: Padding(
                                padding: EdgeInsets.symmetric(vertical: 8),
                                child: SizedBox(
                                  width: 24,
                                  height: 24,
                                  child: CircularProgressIndicator(strokeWidth: 2),
                                ),
                              ),
                            );
                          }
                          final message = _messages[index];
                          return _AiMessageBubble(message: message);
                        },
                      ),
          ),
          if (_pickedFileName != null)
            Container(
              padding: const EdgeInsets.fromLTRB(14, 6, 8, 6),
              decoration: BoxDecoration(
                color: colors.surfaceContainerHighest,
                border: Border(top: BorderSide(color: colors.outlineVariant)),
              ),
              child: Row(
                children: [
                  const Icon(Icons.attach_file, size: 18),
                  const SizedBox(width: 6),
                  Expanded(
                    child: Text(
                      _pickedFileName!,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 13),
                    ),
                  ),
                  IconButton(
                    icon: const Icon(Icons.close, size: 18),
                    onPressed: () => setState(() {
                      _pickedFileName = null;
                      _pickedFileBytes = null;
                    }),
                  ),
                ],
              ),
            ),
          SafeArea(
            top: false,
            child: Container(
              padding: const EdgeInsets.fromLTRB(8, 8, 8, 10),
              decoration: BoxDecoration(
                color: colors.surface,
                border: Border(top: BorderSide(color: colors.outlineVariant)),
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.end,
                children: [
                  IconButton(
                    tooltip: l10n.t('ai_attach_file'),
                    onPressed: _sending ? null : _pickFile,
                    icon: const Icon(Icons.attach_file),
                  ),
                  Expanded(
                    child: TextField(
                      controller: _inputController,
                      minLines: 1,
                      maxLines: 4,
                      textInputAction: TextInputAction.send,
                      onSubmitted: (_) => _send(),
                      decoration: InputDecoration(
                        hintText: l10n.t('ai_input_hint'),
                        isDense: true,
                        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                        border: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(22),
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(width: 6),
                  IconButton.filled(
                    onPressed: _sending ? null : _send,
                    icon: _sending
                        ? const SizedBox(
                            width: 18,
                            height: 18,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : const Icon(Icons.send),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _AiMessageBubble extends StatelessWidget {
  const _AiMessageBubble({required this.message});

  final AiMessage message;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final isUser = message.isUser;

    return Align(
      alignment: isUser ? Alignment.centerRight : Alignment.centerLeft,
      child: Container(
        margin: const EdgeInsets.only(bottom: 10),
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.84),
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
        decoration: BoxDecoration(
          color: isUser ? colors.primary : colors.surfaceContainerLow,
          borderRadius: BorderRadius.circular(16),
          border: isUser ? null : Border.all(color: colors.outlineVariant),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (isUser)
              SelectableText(
                message.content,
                style: TextStyle(color: colors.onPrimary, fontSize: 14.5, height: 1.4),
              )
            else ...[
              _FormattedAiText(
                content: message.content,
                textColor: colors.onSurface,
                codeBackground: colors.surfaceContainerHighest,
              ),
              const SizedBox(height: 6),
              Align(
                alignment: Alignment.centerRight,
                child: InkWell(
                  onTap: () {
                    Clipboard.setData(ClipboardData(text: message.content));
                    ScaffoldMessenger.of(context).showSnackBar(
                      SnackBar(content: Text(l10n.t('ai_copied'))),
                    );
                  },
                  child: Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 2),
                    child: Row(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Icon(Icons.copy, size: 14, color: colors.onSurfaceVariant),
                        const SizedBox(width: 4),
                        Text(
                          l10n.t('chat_copy'),
                          style: TextStyle(fontSize: 11.5, color: colors.onSurfaceVariant),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

/// Hiển thị nội dung phản hồi AI gọn sạch: hỗ trợ tiêu đề, gạch đầu dòng, in đậm `**`, in nghiêng `*` và khối code.
class _FormattedAiText extends StatelessWidget {
  const _FormattedAiText({
    required this.content,
    required this.textColor,
    required this.codeBackground,
  });

  final String content;
  final Color textColor;
  final Color codeBackground;

  @override
  Widget build(BuildContext context) {
    final blocks = <Widget>[];
    final lines = content.split('\n');
    var inCode = false;
    final codeBuffer = <String>[];

    for (final rawLine in lines) {
      final line = rawLine.trimRight();
      if (line.trimLeft().startsWith('```')) {
        if (inCode) {
          blocks.add(
            Container(
              width: double.infinity,
              margin: const EdgeInsets.symmetric(vertical: 4),
              padding: const EdgeInsets.all(10),
              decoration: BoxDecoration(
                color: codeBackground,
                borderRadius: BorderRadius.circular(8),
              ),
              child: SelectableText(
                codeBuffer.join('\n'),
                style: TextStyle(
                  fontFamily: 'monospace',
                  fontSize: 12.5,
                  color: textColor,
                ),
              ),
            ),
          );
          codeBuffer.clear();
          inCode = false;
        } else {
          inCode = true;
        }
        continue;
      }

      if (inCode) {
        codeBuffer.add(rawLine);
        continue;
      }

      if (line.trim().isEmpty) {
        blocks.add(const SizedBox(height: 6));
        continue;
      }

      if (line.trim() == '---' || line.trim() == '***') {
        blocks.add(const Divider(height: 14));
        continue;
      }

      final headingMatch = RegExp(r'^(#{1,3})\s+(.+)$').firstMatch(line.trimLeft());
      if (headingMatch != null) {
        final level = headingMatch.group(1)!.length;
        final text = headingMatch.group(2)!;
        blocks.add(
          Padding(
            padding: const EdgeInsets.only(top: 6, bottom: 2),
            child: SelectableText.rich(
              TextSpan(
                style: TextStyle(
                  color: textColor,
                  fontWeight: FontWeight.w700,
                  fontSize: level == 1 ? 16.5 : 15,
                  height: 1.35,
                ),
                children: _parseInline(text),
              ),
            ),
          ),
        );
        continue;
      }

      final bulletMatch = RegExp(r'^(\s*)[*-]\s+(.+)$').firstMatch(line);
      if (bulletMatch != null) {
        final indent = (bulletMatch.group(1)?.length ?? 0) >= 2 ? 14.0 : 4.0;
        final body = bulletMatch.group(2)!;
        blocks.add(
          Padding(
            padding: EdgeInsets.only(left: indent, top: 2, bottom: 2),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('• ', style: TextStyle(color: textColor, fontWeight: FontWeight.w700)),
                Expanded(
                  child: SelectableText.rich(
                    TextSpan(
                      style: TextStyle(color: textColor, fontSize: 14.2, height: 1.4),
                      children: _parseInline(body),
                    ),
                  ),
                ),
              ],
            ),
          ),
        );
        continue;
      }

      blocks.add(
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 2),
          child: SelectableText.rich(
            TextSpan(
              style: TextStyle(color: textColor, fontSize: 14.2, height: 1.42),
              children: _parseInline(line),
            ),
          ),
        ),
      );
    }

    if (inCode && codeBuffer.isNotEmpty) {
      blocks.add(
        Container(
          width: double.infinity,
          margin: const EdgeInsets.symmetric(vertical: 4),
          padding: const EdgeInsets.all(10),
          decoration: BoxDecoration(
            color: codeBackground,
            borderRadius: BorderRadius.circular(8),
          ),
          child: SelectableText(
            codeBuffer.join('\n'),
            style: TextStyle(fontFamily: 'monospace', fontSize: 12.5, color: textColor),
          ),
        ),
      );
    }

    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: blocks);
  }

  List<InlineSpan> _parseInline(String input) {
    final spans = <InlineSpan>[];
    final pattern = RegExp(r'\*\*(.+?)\*\*|`([^`]+?)`|\*(.+?)\*');
    var cursor = 0;

    for (final match in pattern.allMatches(input)) {
      if (match.start > cursor) {
        spans.add(TextSpan(text: input.substring(cursor, match.start)));
      }
      if (match.group(1) != null) {
        spans.add(TextSpan(
          text: match.group(1),
          style: const TextStyle(fontWeight: FontWeight.w700),
        ));
      } else if (match.group(2) != null) {
        spans.add(TextSpan(
          text: match.group(2),
          style: TextStyle(
            fontFamily: 'monospace',
            backgroundColor: codeBackground,
            fontSize: 13,
          ),
        ));
      } else if (match.group(3) != null) {
        spans.add(TextSpan(
          text: match.group(3),
          style: const TextStyle(fontStyle: FontStyle.italic),
        ));
      }
      cursor = match.end;
    }

    if (cursor < input.length) {
      spans.add(TextSpan(text: input.substring(cursor)));
    }
    return spans;
  }
}
