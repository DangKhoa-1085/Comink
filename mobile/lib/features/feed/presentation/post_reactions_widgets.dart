import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/app_avatar.dart';
import '../../../core/widgets/states.dart';
import '../../auth/data/session_controller.dart';
import '../domain/post.dart';

/// Siêu dữ liệu hiển thị cho từng loại cảm xúc bài viết.
class PostReactionMeta {
  const PostReactionMeta({
    required this.type,
    required this.emoji,
    required this.labelKey,
    required this.badgeColor,
    required this.activeTextColor,
  });

  final String type;
  final String emoji;
  final String labelKey;
  final Color badgeColor;
  final Color activeTextColor;
}

/// Danh sách 6 loại cảm xúc theo thứ tự hiển thị chuẩn (khớp backend & Web).
const List<PostReactionMeta> kPostReactions = [
  PostReactionMeta(
    type: 'Like',
    emoji: '👍',
    labelKey: 'feed_reaction_like',
    badgeColor: Color(0xFF0EA5E9),
    activeTextColor: Color(0xFF0284C7),
  ),
  PostReactionMeta(
    type: 'Love',
    emoji: '❤️',
    labelKey: 'feed_reaction_love',
    badgeColor: Color(0xFFF43F5E),
    activeTextColor: Color(0xFFE11D48),
  ),
  PostReactionMeta(
    type: 'Haha',
    emoji: '😆',
    labelKey: 'feed_reaction_haha',
    badgeColor: Color(0xFFFACC15),
    activeTextColor: Color(0xFFD97706),
  ),
  PostReactionMeta(
    type: 'Wow',
    emoji: '😮',
    labelKey: 'feed_reaction_wow',
    badgeColor: Color(0xFFFACC15),
    activeTextColor: Color(0xFFD97706),
  ),
  PostReactionMeta(
    type: 'Sad',
    emoji: '😢',
    labelKey: 'feed_reaction_sad',
    badgeColor: Color(0xFFF59E0B),
    activeTextColor: Color(0xFFD97706),
  ),
  PostReactionMeta(
    type: 'Angry',
    emoji: '😡',
    labelKey: 'feed_reaction_angry',
    badgeColor: Color(0xFFEA580C),
    activeTextColor: Color(0xFFEA580C),
  ),
];

/// Lấy metadata cho loại cảm xúc; rơi về `Like` nếu nhận chuỗi lạ.
PostReactionMeta postReactionMeta(String? type) {
  for (final item in kPostReactions) {
    if (item.type == type) {
      return item;
    }
  }
  return kPostReactions.first;
}

/// Định dạng số lượng gọn kiểu `2,1K` (vi) hoặc `2.1K` (en).
String formatCompactCount(int value, String languageCode) {
  final isVi = languageCode.toLowerCase().startsWith('vi');
  final sep = isVi ? ',' : '.';

  String stripTrailingZero(String raw) =>
      raw.endsWith('.0') ? raw.substring(0, raw.length - 2) : raw;

  if (value >= 1000000) {
    final formatted = stripTrailingZero((value / 1000000).toStringAsFixed(1));
    return '${formatted.replaceAll('.', sep)}M';
  }
  if (value >= 1000) {
    final formatted = stripTrailingZero((value / 1000).toStringAsFixed(1));
    return '${formatted.replaceAll('.', sep)}K';
  }
  return '$value';
}

/// Mở hộp chọn 6 cảm xúc dạng pill khi nhấn giữ nút Thích.
Future<String?> showPostReactionPicker(
  BuildContext context, {
  String? activeReaction,
}) {
  final l10n = AppLocalizations.of(context);
  final colors = Theme.of(context).colorScheme;

  return showDialog<String>(
    context: context,
    barrierColor: Colors.black26,
    builder: (dialogContext) => Dialog(
      backgroundColor: Colors.transparent,
      elevation: 0,
      insetPadding: const EdgeInsets.symmetric(horizontal: 20),
      child: Center(
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
          decoration: BoxDecoration(
            color: colors.surfaceContainerHigh,
            borderRadius: BorderRadius.circular(999),
            border: Border.all(color: colors.outlineVariant),
            boxShadow: const [
              BoxShadow(
                color: Colors.black26,
                blurRadius: 18,
                offset: Offset(0, 6),
              ),
            ],
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              for (final meta in kPostReactions)
                Tooltip(
                  message: l10n.t(meta.labelKey),
                  child: InkWell(
                    borderRadius: BorderRadius.circular(999),
                    onTap: () => Navigator.of(dialogContext).pop(meta.type),
                    child: Container(
                      width: 44,
                      height: 44,
                      alignment: Alignment.center,
                      decoration: BoxDecoration(
                        shape: BoxShape.circle,
                        color: activeReaction == meta.type
                            ? meta.badgeColor.withValues(alpha: 0.2)
                            : Colors.transparent,
                        border: activeReaction == meta.type
                            ? Border.all(color: meta.badgeColor, width: 2)
                            : null,
                      ),
                      child: Text(
                        meta.emoji,
                        style: const TextStyle(fontSize: 24, height: 1),
                      ),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    ),
  );
}

/// Cụm tối đa 3 biểu tượng cảm xúc xếp chồng ở góc phải bài viết.
class PostReactionSummaryBadge extends StatelessWidget {
  const PostReactionSummaryBadge({
    super.key,
    required this.post,
    required this.onTap,
  });

  final Post post;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    if (post.likeCount <= 0) {
      return const SizedBox.shrink();
    }

    final colors = Theme.of(context).colorScheme;
    final top = post.reactionSummary.isNotEmpty
        ? post.reactionSummary.take(3).toList(growable: false)
        : [PostReactionCount(type: 'Like', count: post.likeCount)];

    final width = 22.0 + (top.length - 1) * 14.0;

    return InkWell(
      borderRadius: BorderRadius.circular(999),
      onTap: onTap,
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 6),
        child: SizedBox(
          width: width,
          height: 22,
          child: Stack(
            clipBehavior: Clip.none,
            children: [
              for (var i = 0; i < top.length; i++)
                Positioned(
                  right: (top.length - 1 - i) * 14.0,
                  child: Container(
                    width: 22,
                    height: 22,
                    alignment: Alignment.center,
                    decoration: BoxDecoration(
                      color: postReactionMeta(top[i].type).badgeColor,
                      shape: BoxShape.circle,
                      border: Border.all(color: colors.surface, width: 2),
                    ),
                    child: Text(
                      postReactionMeta(top[i].type).emoji,
                      style: const TextStyle(fontSize: 11, height: 1),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Mở modal bottom sheet danh sách người đã thả cảm xúc trên bài viết.
Future<void> showPostReactionsSheet(
  BuildContext context, {
  required String postId,
  required List<PostReactionCount> initialCounts,
  required int initialTotal,
}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    builder: (_) => _PostReactionsSheet(
      postId: postId,
      initialCounts: initialCounts,
      initialTotal: initialTotal,
    ),
  );
}

class _PostReactionsSheet extends ConsumerStatefulWidget {
  const _PostReactionsSheet({
    required this.postId,
    required this.initialCounts,
    required this.initialTotal,
  });

  final String postId;
  final List<PostReactionCount> initialCounts;
  final int initialTotal;

  @override
  ConsumerState<_PostReactionsSheet> createState() => _PostReactionsSheetState();
}

class _PostReactionsSheetState extends ConsumerState<_PostReactionsSheet> {
  String _activeTab = 'All';
  List<PostReactionCount> _counts = const [];
  int _totalCount = 0;
  List<PostReactionItem> _items = const [];
  String? _nextCursor;
  bool _hasMore = false;
  bool _loading = true;
  bool _loadingMore = false;
  String? _errorCode;
  final Map<String, String> _friendshipOverrides = {};
  final Set<String> _busyUserIds = {};

  @override
  void initState() {
    super.initState();
    _counts = widget.initialCounts;
    _totalCount = widget.initialTotal;
    unawaited(_load(reset: true));
  }

  Future<void> _load({required bool reset}) async {
    if (reset) {
      setState(() {
        _loading = true;
        _errorCode = null;
      });
    } else {
      if (_loadingMore || !_hasMore || _nextCursor == null) {
        return;
      }
      setState(() => _loadingMore = true);
    }

    final requestedTab = _activeTab;
    try {
      final query = <String, dynamic>{'limit': 20};
      if (requestedTab != 'All') {
        query['type'] = requestedTab;
      }
      if (!reset && _nextCursor != null) {
        query['cursor'] = _nextCursor;
      }
      final data = await ref.read(apiClientProvider).get(
            '/api/posts/${widget.postId}/reactions',
            query: query,
          );
      if (!mounted || requestedTab != _activeTab) {
        return;
      }
      final page = data is Map
          ? PostReactionsPage.fromJson(data.cast<String, dynamic>())
          : const PostReactionsPage(
              totalCount: 0,
              counts: [],
              items: [],
              nextCursor: null,
              hasMore: false,
            );

      setState(() {
        _totalCount = page.totalCount;
        _counts = page.counts;
        _items = reset ? page.items : [..._items, ...page.items];
        _nextCursor = page.nextCursor;
        _hasMore = page.hasMore;
        _loading = false;
        _loadingMore = false;
      });
    } on ApiException catch (error) {
      if (!mounted || requestedTab != _activeTab) {
        return;
      }
      setState(() {
        _errorCode = error.code.isNotEmpty ? error.code : 'INTERNAL_ERROR';
        _loading = false;
        _loadingMore = false;
      });
    } catch (_) {
      if (!mounted || requestedTab != _activeTab) {
        return;
      }
      setState(() {
        _errorCode = 'INTERNAL_ERROR';
        _loading = false;
        _loadingMore = false;
      });
    }
  }

  void _selectTab(String tab) {
    if (_activeTab == tab) {
      return;
    }
    setState(() => _activeTab = tab);
    unawaited(_load(reset: true));
  }

  Future<void> _sendOrAcceptFriend(String userId, String currentRelation) async {
    if (_busyUserIds.contains(userId)) {
      return;
    }
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busyUserIds.add(userId));
    try {
      // Backend tự chấp nhận nếu đối phương đã gửi lời mời trước đó.
      final data = await ref.read(apiClientProvider).post(
        '/api/friendships/requests',
        data: {'addresseeId': userId},
      );
      if (!mounted) {
        return;
      }
      final status = data is Map ? data['status']?.toString() : null;
      final accepted = status == 'Accepted' || currentRelation == 'IncomingPending';
      setState(() {
        _friendshipOverrides[userId] = accepted ? 'Friends' : 'OutgoingPending';
      });
      messenger.showSnackBar(
        SnackBar(
          content: Text(
            accepted
                ? l10n.t('feed_friend_request_accepted')
                : l10n.t('feed_friend_request_sent'),
          ),
        ),
      );
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _busyUserIds.remove(userId));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final lang = l10n.locale.languageCode;
    final me = ref.watch(sessionControllerProvider).user?.id;
    final maxHeight = MediaQuery.sizeOf(context).height * 0.72;

    final primaryTabs = _counts.take(3).toList(growable: false);
    final overflowTabs = _counts.length > 3
        ? _counts.sublist(3)
        : const <PostReactionCount>[];
    final activeInOverflow = overflowTabs.any((entry) => entry.type == _activeTab);

    return ConstrainedBox(
      constraints: BoxConstraints(maxHeight: maxHeight),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12),
            child: Row(
              children: [
                Expanded(
                  child: SingleChildScrollView(
                    scrollDirection: Axis.horizontal,
                    child: Row(
                      children: [
                        _ReactionTabButton(
                          selected: _activeTab == 'All',
                          label: _totalCount > 0
                              ? '${l10n.t('feed_reactions_all')} ${formatCompactCount(_totalCount, lang)}'
                              : l10n.t('feed_reactions_all'),
                          onTap: () => _selectTab('All'),
                        ),
                        for (final entry in primaryTabs)
                          _ReactionTabButton(
                            selected: _activeTab == entry.type,
                            meta: postReactionMeta(entry.type),
                            label: formatCompactCount(entry.count, lang),
                            onTap: () => _selectTab(entry.type),
                          ),
                        if (overflowTabs.isNotEmpty)
                          PopupMenuButton<String>(
                            onSelected: _selectTab,
                            itemBuilder: (_) => [
                              for (final entry in overflowTabs)
                                PopupMenuItem<String>(
                                  value: entry.type,
                                  child: Row(
                                    children: [
                                      Text(
                                        postReactionMeta(entry.type).emoji,
                                        style: const TextStyle(fontSize: 16),
                                      ),
                                      const SizedBox(width: 8),
                                      Expanded(
                                        child: Text(
                                          l10n.t(postReactionMeta(entry.type).labelKey),
                                        ),
                                      ),
                                      Text(
                                        formatCompactCount(entry.count, lang),
                                        style: TextStyle(
                                          fontSize: 12,
                                          color: colors.onSurfaceVariant,
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                            ],
                            child: Padding(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 10,
                                vertical: 10,
                              ),
                              child: Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Text(
                                    activeInOverflow
                                        ? postReactionMeta(_activeTab).emoji
                                        : l10n.t('feed_reactions_more'),
                                    style: TextStyle(
                                      fontSize: 13,
                                      fontWeight: FontWeight.w600,
                                      color: activeInOverflow
                                          ? colors.primary
                                          : colors.onSurfaceVariant,
                                    ),
                                  ),
                                  Icon(
                                    Icons.arrow_drop_down,
                                    size: 18,
                                    color: activeInOverflow
                                        ? colors.primary
                                        : colors.onSurfaceVariant,
                                  ),
                                ],
                              ),
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
                IconButton(
                  onPressed: () => Navigator.of(context).pop(),
                  tooltip: l10n.t('common_close'),
                  icon: const Icon(Icons.close),
                ),
              ],
            ),
          ),
          Divider(height: 1, color: colors.outlineVariant.withValues(alpha: 0.6)),
          Flexible(
            child: _buildList(l10n, colors, me),
          ),
        ],
      ),
    );
  }

  Widget _buildList(AppLocalizations l10n, ColorScheme colors, String? me) {
    if (_loading) {
      return const SizedBox(
        height: 180,
        child: Center(child: CircularProgressIndicator()),
      );
    }

    if (_errorCode != null) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 20),
        child: ErrorState(
          message: l10n.error(_errorCode),
          retryLabel: l10n.t('common_retry'),
          onRetry: () => unawaited(_load(reset: true)),
        ),
      );
    }

    if (_items.isEmpty) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 20),
        child: EmptyState(
          icon: Icons.sentiment_satisfied_alt_outlined,
          message: l10n.t('feed_reactions_empty'),
        ),
      );
    }

    return ListView.separated(
      shrinkWrap: true,
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 20),
      itemCount: _items.length + (_hasMore ? 1 : 0),
      separatorBuilder: (_, _) => const SizedBox(height: 10),
      itemBuilder: (context, index) {
        if (index == _items.length) {
          return Center(
            child: _loadingMore
                ? const Padding(
                    padding: EdgeInsets.all(8),
                    child: SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    ),
                  )
                : TextButton(
                    onPressed: () => unawaited(_load(reset: false)),
                    child: Text(l10n.t('feed_load_more')),
                  ),
          );
        }

        final item = _items[index];
        final meta = postReactionMeta(item.reactionType);
        final isSelf = me != null && item.user.id == me;
        final relation = _friendshipOverrides[item.user.id] ??
            item.user.relationship.friendship;
        final busy = _busyUserIds.contains(item.user.id);

        return Row(
          children: [
            GestureDetector(
              onTap: () {
                Navigator.of(context).pop();
                context.push('/users/${item.user.id}');
              },
              child: SizedBox(
                width: 44,
                height: 44,
                child: Stack(
                  clipBehavior: Clip.none,
                  children: [
                    AppAvatar(
                      name: item.user.displayName,
                      url: item.user.avatarUrl,
                      radius: 21,
                    ),
                    Positioned(
                      right: -2,
                      bottom: -2,
                      child: Container(
                        width: 20,
                        height: 20,
                        alignment: Alignment.center,
                        decoration: BoxDecoration(
                          color: meta.badgeColor,
                          shape: BoxShape.circle,
                          border: Border.all(color: colors.surface, width: 2),
                        ),
                        child: Text(
                          meta.emoji,
                          style: const TextStyle(fontSize: 10, height: 1),
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: GestureDetector(
                onTap: () {
                  Navigator.of(context).pop();
                  context.push('/users/${item.user.id}');
                },
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      item.user.displayName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(
                        fontWeight: FontWeight.w600,
                        fontSize: 14,
                      ),
                    ),
                    Text(
                      '@${item.user.userName}',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 12,
                        color: colors.onSurfaceVariant,
                      ),
                    ),
                  ],
                ),
              ),
            ),
            if (!isSelf) ...[
              const SizedBox(width: 8),
              _buildRelationButton(
                l10n: l10n,
                colors: colors,
                userId: item.user.id,
                relation: relation,
                busy: busy,
              ),
            ],
          ],
        );
      },
    );
  }

  Widget _buildRelationButton({
    required AppLocalizations l10n,
    required ColorScheme colors,
    required String userId,
    required String relation,
    required bool busy,
  }) {
    if (relation == 'None') {
      return FilledButton.tonalIcon(
        onPressed: busy ? null : () => unawaited(_sendOrAcceptFriend(userId, relation)),
        style: FilledButton.styleFrom(
          visualDensity: VisualDensity.compact,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
        ),
        icon: const Icon(Icons.person_add_outlined, size: 16),
        label: Text(
          l10n.t('feed_friend_add'),
          style: const TextStyle(fontSize: 12),
        ),
      );
    }

    if (relation == 'IncomingPending') {
      return FilledButton.icon(
        onPressed: busy ? null : () => unawaited(_sendOrAcceptFriend(userId, relation)),
        style: FilledButton.styleFrom(
          visualDensity: VisualDensity.compact,
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
        ),
        icon: const Icon(Icons.person_add_alt_1_outlined, size: 16),
        label: Text(
          l10n.t('feed_friend_accept'),
          style: const TextStyle(fontSize: 12),
        ),
      );
    }

    if (relation == 'OutgoingPending') {
      return Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
        decoration: BoxDecoration(
          color: colors.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(10),
        ),
        child: Text(
          l10n.t('feed_friend_pending_out'),
          style: TextStyle(fontSize: 12, color: colors.onSurfaceVariant),
        ),
      );
    }

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: colors.primaryContainer.withValues(alpha: 0.45),
        borderRadius: BorderRadius.circular(10),
      ),
      child: Text(
        l10n.t('feed_friend_connected'),
        style: TextStyle(
          fontSize: 12,
          fontWeight: FontWeight.w600,
          color: colors.primary,
        ),
      ),
    );
  }
}

class _ReactionTabButton extends StatelessWidget {
  const _ReactionTabButton({
    required this.selected,
    required this.label,
    required this.onTap,
    this.meta,
  });

  final bool selected;
  final String label;
  final VoidCallback onTap;
  final PostReactionMeta? meta;

  @override
  Widget build(BuildContext context) {
    final colors = Theme.of(context).colorScheme;
    final activeColor = meta?.activeTextColor ?? colors.primary;

    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(8),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 10),
        decoration: BoxDecoration(
          border: Border(
            bottom: BorderSide(
              color: selected ? colors.primary : Colors.transparent,
              width: 2.5,
            ),
          ),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (meta != null) ...[
              Container(
                width: 20,
                height: 20,
                alignment: Alignment.center,
                decoration: BoxDecoration(
                  color: meta!.badgeColor,
                  shape: BoxShape.circle,
                ),
                child: Text(
                  meta!.emoji,
                  style: const TextStyle(fontSize: 11, height: 1),
                ),
              ),
              const SizedBox(width: 5),
            ],
            Text(
              label,
              style: TextStyle(
                fontSize: 13,
                fontWeight: FontWeight.w600,
                color: selected ? activeColor : colors.onSurfaceVariant,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
