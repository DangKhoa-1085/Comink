import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/app_avatar.dart';
import '../../../core/widgets/states.dart';
import '../../calls/domain/call_format.dart';
import '../data/chat_providers.dart';
import '../data/e2ee_crypto.dart';
import '../data/e2ee_manager.dart';
import '../domain/chat_models.dart';
import '../domain/conversation_categories.dart';
import 'create_group_dialog.dart';
import 'hidden_chats_sheet.dart';
import 'message_search_page.dart';

enum _ChatFilter { all, unread, groups }

/// Tab Tin nhắn: danh sách hội thoại 1–1 và nhóm với bộ lọc, phân loại thẻ màu, ghim,
/// ẩn hội thoại bằng mã PIN và menu 6 thao tác hội thoại.
class ChatsPage extends ConsumerStatefulWidget {
  const ChatsPage({super.key});

  @override
  ConsumerState<ChatsPage> createState() => _ChatsPageState();
}

class _ChatsPageState extends ConsumerState<ChatsPage> {
  _ChatFilter _filter = _ChatFilter.all;
  String? _selectedCategory;

  Future<void> _showConversationActions(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final hasUnread = conversation.hasUnread;

    final action = await showModalBottomSheet<String>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 14, 16, 6),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      conversation.displayTitle,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: Theme.of(context).textTheme.titleSmall?.copyWith(
                            fontWeight: FontWeight.w800,
                          ),
                    ),
                  ),
                ],
              ),
            ),
            const Divider(height: 1),
            ListTile(
              leading: Icon(
                conversation.isPinned ? Icons.push_pin : Icons.push_pin_outlined,
              ),
              title: Text(
                conversation.isPinned
                    ? l10n.t('chat_action_unpin')
                    : l10n.t('chat_action_pin'),
              ),
              onTap: () => Navigator.of(sheetContext).pop('pin'),
            ),
            ListTile(
              leading: const Icon(Icons.label_outline),
              title: Text(l10n.t('chat_action_category')),
              trailing: conversation.category != null
                  ? _CategoryBadge(categoryId: conversation.category!)
                  : null,
              onTap: () => Navigator.of(sheetContext).pop('category'),
            ),
            ListTile(
              leading: Icon(
                hasUnread ? Icons.mark_chat_read_outlined : Icons.mark_chat_unread_outlined,
              ),
              title: Text(
                hasUnread
                    ? l10n.t('chat_action_mark_read')
                    : l10n.t('chat_action_mark_unread'),
              ),
              onTap: () => Navigator.of(sheetContext).pop('unread'),
            ),
            ListTile(
              leading: Icon(
                conversation.isMuted
                    ? Icons.notifications_active_outlined
                    : Icons.notifications_off_outlined,
              ),
              title: Text(
                conversation.isMuted ? l10n.t('chat_unmute') : l10n.t('chat_mute'),
              ),
              onTap: () => Navigator.of(sheetContext).pop('mute'),
            ),
            ListTile(
              leading: const Icon(Icons.visibility_off_outlined),
              title: Text(l10n.t('chat_action_hide')),
              onTap: () => Navigator.of(sheetContext).pop('hide'),
            ),
            ListTile(
              leading: Icon(Icons.delete_outline, color: colors.error),
              title: Text(
                l10n.t('chat_action_delete_for_me'),
                style: TextStyle(color: colors.error, fontWeight: FontWeight.w600),
              ),
              onTap: () => Navigator.of(sheetContext).pop('delete'),
            ),
          ],
        ),
      ),
    );

    if (!mounted || action == null) {
      return;
    }

    switch (action) {
      case 'pin':
        await _togglePin(conversation);
      case 'category':
        await _chooseCategory(conversation);
      case 'unread':
        await _toggleUnread(conversation);
      case 'mute':
        await _chooseMute(conversation);
      case 'hide':
        await _hideConversation(conversation);
      case 'delete':
        await _confirmDeleteForMe(conversation);
    }
  }

  Future<void> _togglePin(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final nextPinned = !conversation.isPinned;
    try {
      await ref.read(apiClientProvider).put(
        '/api/conversations/${conversation.id}/pin',
        data: {'isPinned': nextPinned},
      );
      ref.invalidate(conversationsProvider);
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(
            content: Text(
              l10n.t(nextPinned ? 'chat_action_pinned_ok' : 'chat_action_unpinned_ok'),
            ),
          ),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _chooseCategory(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);

    final selected = await showModalBottomSheet<String>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 14, 16, 6),
              child: Text(
                l10n.t('chat_action_category'),
                style: Theme.of(context).textTheme.titleSmall?.copyWith(
                      fontWeight: FontWeight.w800,
                    ),
              ),
            ),
            const Divider(height: 1),
            for (final meta in conversationCategories)
              ListTile(
                leading: Container(
                  width: 14,
                  height: 14,
                  decoration: BoxDecoration(
                    color: meta.color,
                    shape: BoxShape.circle,
                  ),
                ),
                title: Text(l10n.t(meta.labelKey)),
                trailing: conversation.category == meta.id
                    ? Icon(Icons.check, color: meta.color)
                    : null,
                onTap: () => Navigator.of(sheetContext).pop(meta.id),
              ),
            if (conversation.category != null)
              ListTile(
                leading: const Icon(Icons.clear),
                title: Text(l10n.t('chat_cat_clear')),
                onTap: () => Navigator.of(sheetContext).pop('__clear__'),
              ),
          ],
        ),
      ),
    );

    if (!mounted || selected == null) {
      return;
    }

    final categoryValue = selected == '__clear__' ? null : selected;
    try {
      await ref.read(apiClientProvider).put(
        '/api/conversations/${conversation.id}/category',
        data: {'category': categoryValue},
      );
      ref.invalidate(conversationsProvider);
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(
            content: Text(
              l10n.t(
                categoryValue == null
                    ? 'chat_action_category_cleared'
                    : 'chat_action_category_ok',
              ),
            ),
          ),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _toggleUnread(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final nextUnread = !conversation.hasUnread;
    try {
      await ref.read(apiClientProvider).put(
        '/api/conversations/${conversation.id}/unread',
        data: {'isUnread': nextUnread},
      );
      ref.invalidate(conversationsProvider);
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(
            content: Text(
              l10n.t(
                nextUnread ? 'chat_action_marked_unread' : 'chat_action_marked_read',
              ),
            ),
          ),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _chooseMute(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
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
            if (conversation.isMuted)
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
    if (!mounted || choice == null) {
      return;
    }

    try {
      await ref.read(apiClientProvider).put(
        '/api/conversations/${conversation.id}/mute',
        data: {'duration': choice},
      );
      ref.invalidate(conversationsProvider);
      ref.invalidate(conversationDetailProvider(conversation.id));
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(
            content: Text(
              choice == 'Off' ? l10n.t('chat_unmuted') : l10n.t('chat_muted'),
            ),
          ),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _hideConversation(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);

    var hasPin = ref.read(hiddenPinStatusProvider).asData?.value.hasPin;
    if (hasPin == null) {
      try {
        final raw = await ref.read(apiClientProvider).get('/api/conversations/hidden/status');
        if (raw is Map) {
          hasPin = HiddenPinStatus.fromJson(raw.cast<String, dynamic>()).hasPin;
        }
      } on ApiException catch (error) {
        if (mounted) {
          messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
        }
        return;
      }
    }

    if (!mounted) {
      return;
    }

    if (hasPin == true) {
      try {
        await ref.read(apiClientProvider).put(
          '/api/conversations/${conversation.id}/hide',
          data: {'isHidden': true},
        );
        ref.invalidate(conversationsProvider);
        ref.invalidate(hiddenPinStatusProvider);
        ref.invalidate(conversationDetailProvider(conversation.id));
        if (mounted) {
          messenger.showSnackBar(
            SnackBar(content: Text(l10n.t('chat_action_hidden_ok'))),
          );
        }
      } on ApiException catch (error) {
        if (mounted) {
          messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
        }
      }
      return;
    }

    final hidden = await showSetupPinAndHideDialog(
      context,
      ref,
      conversationId: conversation.id,
      conversationName: conversation.displayTitle,
    );
    if (hidden && mounted) {
      messenger.showSnackBar(
        SnackBar(content: Text(l10n.t('chat_action_hidden_ok'))),
      );
    }
  }

  Future<void> _confirmDeleteForMe(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final colors = Theme.of(context).colorScheme;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text(l10n.t('chat_action_delete_title')),
        content: Text(
          l10n.t('chat_action_delete_desc', {'name': conversation.displayTitle}),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: Text(l10n.t('common_cancel')),
          ),
          FilledButton(
            style: FilledButton.styleFrom(backgroundColor: colors.error),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: Text(l10n.t('chat_action_delete_for_me')),
          ),
        ],
      ),
    );

    if (confirmed != true || !mounted) {
      return;
    }

    try {
      await ref.read(apiClientProvider).delete('/api/conversations/${conversation.id}');
      ref.invalidate(conversationsProvider);
      ref.invalidate(messagesProvider(conversation.id));
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(content: Text(l10n.t('chat_action_deleted_ok'))),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final conversations = ref.watch(conversationsProvider);
    final hiddenStatus = ref.watch(hiddenPinStatusProvider).asData?.value;
    final hiddenCount = hiddenStatus?.hiddenCount ?? 0;

    return Scaffold(
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 12, 12, 8),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        l10n.t('chats_title'),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: Theme.of(context).textTheme.headlineSmall?.copyWith(
                              fontWeight: FontWeight.w800,
                            ),
                      ),
                    ),
                    IconButton(
                      tooltip: l10n.t('chat_hidden_title'),
                      onPressed: () => showHiddenChatsSheet(context, ref),
                      icon: Badge(
                        isLabelVisible: hiddenCount > 0,
                        label: Text('$hiddenCount'),
                        child: const Icon(Icons.lock_outline),
                      ),
                    ),
                    IconButton(
                      tooltip: l10n.t('chat_search_all_messages'),
                      onPressed: () async {
                        final selection = await Navigator.of(context).push<MessageSearchSelection>(
                          MaterialPageRoute(builder: (_) => const MessageSearchPage()),
                        );
                        if (selection != null && context.mounted) {
                          context.push(
                            '/chats/${selection.result.conversationId}'
                            '?focus=${selection.result.messageId}'
                            '&q=${Uri.encodeQueryComponent(selection.query)}',
                          );
                        }
                      },
                      icon: const Icon(Icons.search),
                    ),
                    IconButton(
                      tooltip: l10n.t('common_retry'),
                      onPressed: () {
                        ref.invalidate(conversationsProvider);
                        ref.invalidate(hiddenPinStatusProvider);
                      },
                      icon: const Icon(Icons.refresh),
                    ),
                    const SizedBox(width: 4),
                    FilledButton.icon(
                      onPressed: () async {
                        final conversationId = await showDialog<String>(
                          context: context,
                          builder: (_) => const CreateGroupDialog(),
                        );
                        if (conversationId != null && context.mounted) {
                          context.push('/chats/$conversationId');
                        }
                      },
                      style: FilledButton.styleFrom(
                        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                      ),
                      icon: const Icon(Icons.group_add_outlined, size: 18),
                      label: Text(l10n.t('chats_create_group')),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  children: [
                    ChoiceChip(
                      selected: _filter == _ChatFilter.all,
                      onSelected: (_) => setState(() => _filter = _ChatFilter.all),
                      label: Text(l10n.t('chats_filter_all')),
                    ),
                    ChoiceChip(
                      selected: _filter == _ChatFilter.unread,
                      onSelected: (_) => setState(() => _filter = _ChatFilter.unread),
                      label: Text(l10n.t('chats_filter_unread')),
                    ),
                    ChoiceChip(
                      selected: _filter == _ChatFilter.groups,
                      onSelected: (_) => setState(() => _filter = _ChatFilter.groups),
                      label: Text(l10n.t('chats_filter_groups')),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                // Thanh thẻ phân loại màu giống Web (Kiểu A)
                SizedBox(
                  height: 34,
                  child: ListView(
                    scrollDirection: Axis.horizontal,
                    children: [
                      if (_selectedCategory != null)
                        Padding(
                          padding: const EdgeInsets.only(right: 6),
                          child: ActionChip(
                            avatar: const Icon(Icons.close, size: 14),
                            label: Text(l10n.t('chat_cat_all')),
                            visualDensity: VisualDensity.compact,
                            onPressed: () => setState(() => _selectedCategory = null),
                          ),
                        ),
                      for (final meta in conversationCategories)
                        Padding(
                          padding: const EdgeInsets.only(right: 6),
                          child: FilterChip(
                            selected: _selectedCategory == meta.id,
                            showCheckmark: false,
                            visualDensity: VisualDensity.compact,
                            selectedColor: meta.color.withValues(alpha: 0.16),
                            side: BorderSide(
                              color: _selectedCategory == meta.id
                                  ? meta.color
                                  : colors.outlineVariant,
                            ),
                            avatar: Container(
                              width: 9,
                              height: 9,
                              decoration: BoxDecoration(
                                color: meta.color,
                                shape: BoxShape.circle,
                              ),
                            ),
                            label: Text(
                              l10n.t(meta.labelKey),
                              style: TextStyle(
                                fontSize: 12,
                                fontWeight: _selectedCategory == meta.id
                                    ? FontWeight.w700
                                    : FontWeight.w500,
                                color: _selectedCategory == meta.id
                                    ? meta.color
                                    : colors.onSurface,
                              ),
                            ),
                            onSelected: (selected) => setState(
                              () => _selectedCategory = selected ? meta.id : null,
                            ),
                          ),
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ),
          Divider(height: 1, color: colors.outlineVariant),
          Expanded(
            child: conversations.when(
              data: (items) {
                var filtered = switch (_filter) {
                  _ChatFilter.all => items,
                  _ChatFilter.unread => items.where((item) => item.hasUnread).toList(),
                  _ChatFilter.groups => items.where((item) => item.isGroup).toList(),
                };
                if (_selectedCategory != null) {
                  filtered = filtered
                      .where((item) => item.category == _selectedCategory)
                      .toList();
                }

                return RefreshIndicator(
                  onRefresh: () async {
                    ref.invalidate(conversationsProvider);
                    ref.invalidate(hiddenPinStatusProvider);
                    await ref.read(conversationsProvider.future);
                  },
                  child: filtered.isEmpty
                      ? ListView(
                          physics: const AlwaysScrollableScrollPhysics(),
                          children: [
                            SizedBox(height: MediaQuery.sizeOf(context).height * 0.18),
                            EmptyState(
                              message: l10n.t('chats_empty'),
                              icon: Icons.chat_bubble_outline,
                            ),
                          ],
                        )
                      : ListView.separated(
                          padding: const EdgeInsets.fromLTRB(12, 10, 12, 24),
                          itemCount: filtered.length,
                          separatorBuilder: (_, _) => const SizedBox(height: 8),
                          itemBuilder: (context, index) => _ConversationTile(
                            conversation: filtered[index],
                            onTap: () => context.push('/chats/${filtered[index].id}'),
                            onMore: () => _showConversationActions(filtered[index]),
                          ),
                        ),
                );
              },
              loading: () => const Center(child: CircularProgressIndicator()),
              error: (error, _) => ErrorState(
                message: l10n.error(error is ApiException ? error.code : 'INTERNAL_ERROR'),
                retryLabel: l10n.t('common_retry'),
                onRetry: () => ref.invalidate(conversationsProvider),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _ConversationTile extends StatelessWidget {
  const _ConversationTile({
    required this.conversation,
    required this.onTap,
    required this.onMore,
  });

  final ConversationSummary conversation;
  final VoidCallback onTap;
  final VoidCallback onMore;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final title = conversation.displayTitle;
    final lastMessage = conversation.lastMessage;
    final staticPreview = lastMessage == null
        ? ''
        : (lastMessage.isDeleted
            ? l10n.t('chat_recalled')
            : lastMessage.type == 'Image'
                ? l10n.t('chat_image')
                : lastMessage.type == 'Video'
                    ? l10n.t('chat_video')
                    : lastMessage.type == 'File'
                        ? l10n.t('chat_file')
                        : lastMessage.type == 'Call'
                            ? formatCallMessage(lastMessage.preview, l10n)
                            : lastMessage.preview);
    final isEncryptedPreview = lastMessage != null &&
        !lastMessage.isDeleted &&
        lastMessage.type != 'Call' &&
        (lastMessage.isEncrypted ||
            E2eeCrypto.parseE2eeEnvelope(lastMessage.preview) != null);

    return Card(
      child: ListTile(
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18)),
        contentPadding: const EdgeInsets.fromLTRB(12, 4, 4, 4),
        onTap: onTap,
        onLongPress: onMore,
        leading: conversation.isGroup
            ? (conversation.avatarUrl != null && conversation.avatarUrl!.isNotEmpty
                ? AppAvatar(
                    name: title,
                    url: conversation.avatarUrl,
                    radius: 24,
                  )
                : CircleAvatar(
                    radius: 24,
                    backgroundColor: colors.primaryContainer,
                    child: Icon(Icons.groups, color: colors.onPrimaryContainer),
                  ))
            : Stack(
                clipBehavior: Clip.none,
                children: [
                  AppAvatar(
                    name: title,
                    url: conversation.avatarUrl,
                    radius: 24,
                  ),
                  // Chấm online (NC GĐ 7): chỉ chat 1–1 mới có trạng thái của người kia.
                  if (conversation.peer?.isOnline == true)
                    Positioned(
                      right: 0,
                      bottom: 0,
                      child: Container(
                        width: 13,
                        height: 13,
                        decoration: BoxDecoration(
                          color: const Color(0xFF10B981),
                          shape: BoxShape.circle,
                          border: Border.all(color: colors.surface, width: 2),
                        ),
                      ),
                    ),
                ],
              ),
        title: Row(
          children: [
            if (conversation.isPinned)
              Padding(
                padding: const EdgeInsets.only(right: 4),
                child: Icon(
                  Icons.push_pin,
                  size: 13,
                  color: colors.primary,
                ),
              ),
            Expanded(
              child: Text(
                title,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  fontWeight: conversation.hasUnread ? FontWeight.w700 : FontWeight.w600,
                ),
              ),
            ),
            if (conversation.isMuted)
              Padding(
                padding: const EdgeInsets.only(left: 4),
                child: Icon(
                  Icons.notifications_off_outlined,
                  size: 14,
                  color: colors.onSurfaceVariant,
                  semanticLabel: l10n.t('chat_muted'),
                ),
              ),
            if (conversation.lastMessageAt != null)
              Padding(
                padding: const EdgeInsets.only(left: 6),
                child: Text(
                  MaterialLocalizations.of(context).formatShortDate(conversation.lastMessageAt!),
                  style: TextStyle(fontSize: 11, color: colors.onSurfaceVariant),
                ),
              ),
          ],
        ),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          mainAxisSize: MainAxisSize.min,
          children: [
            if (isEncryptedPreview)
              _EncryptedPreviewText(
                conversationId: conversation.id,
                rawPreview: lastMessage.preview,
                style: TextStyle(
                  color: conversation.hasUnread ? colors.onSurface : colors.onSurfaceVariant,
                  fontWeight: conversation.hasUnread ? FontWeight.w600 : FontWeight.w400,
                ),
              )
            else
              Text(
                staticPreview,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  color: conversation.hasUnread ? colors.onSurface : colors.onSurfaceVariant,
                  fontWeight: conversation.hasUnread ? FontWeight.w600 : FontWeight.w400,
                ),
              ),
            if (conversation.category != null) ...[
              const SizedBox(height: 4),
              _CategoryBadge(categoryId: conversation.category!),
            ],
          ],
        ),
        trailing: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Column(
              mainAxisAlignment: MainAxisAlignment.center,
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                if (conversation.unreadCount > 0)
                  Container(
                    constraints: const BoxConstraints(minWidth: 20),
                    padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
                    decoration: BoxDecoration(
                      color: colors.primary,
                      borderRadius: BorderRadius.circular(10),
                    ),
                    child: Text(
                      conversation.unreadCount > 99 ? '99+' : '${conversation.unreadCount}',
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        fontSize: 11,
                        fontWeight: FontWeight.w700,
                        color: colors.onPrimary,
                      ),
                    ),
                  )
                else if (conversation.isMarkedUnread)
                  Container(
                    width: 10,
                    height: 10,
                    decoration: BoxDecoration(
                      color: colors.primary,
                      shape: BoxShape.circle,
                    ),
                  ),
                if (conversation.isGroup)
                  Text(
                    '${conversation.memberCount}',
                    style: TextStyle(fontSize: 12, color: colors.onSurfaceVariant),
                  ),
              ],
            ),
            IconButton(
              onPressed: onMore,
              icon: Icon(Icons.more_vert, size: 18, color: colors.onSurfaceVariant),
              visualDensity: VisualDensity.compact,
              tooltip: l10n.t('chat_more'),
            ),
          ],
        ),
      ),
    );
  }
}

class _CategoryBadge extends StatelessWidget {
  const _CategoryBadge({required this.categoryId});

  final String categoryId;

  @override
  Widget build(BuildContext context) {
    final meta = getCategoryMeta(categoryId);
    if (meta == null) {
      return const SizedBox.shrink();
    }
    final l10n = AppLocalizations.of(context);
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
      decoration: BoxDecoration(
        color: meta.color.withValues(alpha: 0.14),
        borderRadius: BorderRadius.circular(8),
        border: Border.all(color: meta.color.withValues(alpha: 0.32)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 6,
            height: 6,
            decoration: BoxDecoration(color: meta.color, shape: BoxShape.circle),
          ),
          const SizedBox(width: 4),
          Text(
            l10n.t(meta.labelKey),
            style: TextStyle(
              fontSize: 10.5,
              fontWeight: FontWeight.w700,
              color: meta.color,
            ),
          ),
        ],
      ),
    );
  }
}

class _EncryptedPreviewText extends ConsumerStatefulWidget {
  const _EncryptedPreviewText({
    required this.conversationId,
    required this.rawPreview,
    required this.style,
  });

  final String conversationId;
  final String rawPreview;
  final TextStyle style;

  @override
  ConsumerState<_EncryptedPreviewText> createState() =>
      _EncryptedPreviewTextState();
}

class _EncryptedPreviewTextState extends ConsumerState<_EncryptedPreviewText> {
  String? _resolved;
  int _lastRev = -1;

  @override
  void initState() {
    super.initState();
    _resolve();
  }

  @override
  void didUpdateWidget(covariant _EncryptedPreviewText oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.conversationId != widget.conversationId ||
        oldWidget.rawPreview != widget.rawPreview) {
      _resolved = null;
      _resolve();
    }
  }

  Future<void> _resolve() async {
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final cached = e2ee.getCachedDecrypted(widget.conversationId, widget.rawPreview);
    if (cached != null && !cached.failed) {
      if (mounted) {
        setState(() => _resolved = cached.text);
      }
      return;
    }

    final result = await e2ee.decryptMessageContent(
      widget.conversationId,
      widget.rawPreview,
      isEncryptedHint: true,
    );
    if (!mounted) return;
    if (!result.failed) {
      setState(() {
        _resolved = result.text.trim().isNotEmpty ? result.text.trim() : null;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final rev = ref.watch(e2eeControllerProvider.select((s) => s.keyRevision));
    if (_lastRev != rev) {
      _lastRev = rev;
      if (_resolved == null) {
        Future.microtask(_resolve);
      }
    }

    final display = (_resolved != null && _resolved!.isNotEmpty)
        ? _resolved!
        : l10n.t('e2ee_encrypted_preview');

    return Text(
      display,
      maxLines: 1,
      overflow: TextOverflow.ellipsis,
      style: widget.style,
    );
  }
}
