import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/app_config.dart';
import '../../../core/i18n/app_localizations.dart';
import '../../../core/models/paged_result.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/media_viewers.dart';
import '../../../core/widgets/states.dart';
import '../../media/data/media_service.dart';
import '../../media/domain/media_models.dart';
import '../data/e2ee_crypto.dart';
import '../data/e2ee_manager.dart';
import '../domain/chat_models.dart';

/// Mở kho Ảnh, Video & Tệp đã gửi trong hội thoại (`GET /api/conversations/{id}/media`).
Future<void> showConversationMediaSheet(
  BuildContext context, {
  required String conversationId,
}) async {
  await Navigator.of(context).push<void>(
    MaterialPageRoute<void>(
      builder: (_) => _ConversationMediaPage(conversationId: conversationId),
    ),
  );
}

class _ConversationMediaPage extends ConsumerStatefulWidget {
  const _ConversationMediaPage({required this.conversationId});

  final String conversationId;

  @override
  ConsumerState<_ConversationMediaPage> createState() =>
      _ConversationMediaPageState();
}

class _ConversationMediaPageState extends ConsumerState<_ConversationMediaPage> {
  String _type = 'All';
  bool _loading = true;
  bool _loadingMore = false;
  String? _errorCode;
  String? _nextCursor;
  bool _hasMore = false;
  final List<ConversationMediaItem> _items = [];

  @override
  void initState() {
    super.initState();
    unawaited(_load(reset: true));
  }

  Future<void> _load({required bool reset}) async {
    if (reset) {
      setState(() {
        _loading = true;
        _errorCode = null;
        _nextCursor = null;
        _hasMore = false;
        _items.clear();
      });
    } else {
      if (!_hasMore || _loadingMore || _nextCursor == null) {
        return;
      }
      setState(() => _loadingMore = true);
    }

    try {
      final data = await ref.read(apiClientProvider).get(
        '/api/conversations/${widget.conversationId}/media',
        query: <String, dynamic>{
          'limit': 24,
          if (_type != 'All') 'type': _type,
          if (!reset && _nextCursor != null) 'cursor': _nextCursor,
        },
      );
      final page = PagedResult.fromJson(data, ConversationMediaItem.fromJson);
      await _hydrateE2eeMetadataIfNeeded(page.items);
      if (!mounted) {
        return;
      }
      setState(() {
        _items.addAll(page.items);
        _nextCursor = page.nextCursor;
        _hasMore = page.hasMore;
        _loading = false;
        _loadingMore = false;
      });
    } on ApiException catch (error) {
      if (!mounted) {
        return;
      }
      setState(() {
        _loading = false;
        _loadingMore = false;
        _errorCode = error.code;
      });
    }
  }

  void _changeType(String nextType) {
    if (_type == nextType) {
      return;
    }
    setState(() => _type = nextType);
    unawaited(_load(reset: true));
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;

    final imageUrls = _items
        .where((item) => item.isImage)
        .map((item) => item.url)
        .toList(growable: false);

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.t('chat_shared_media')),
        shape: Border(bottom: BorderSide(color: colors.outlineVariant)),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 10, 12, 8),
            child: SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              child: Row(
                children: [
                  for (final entry in <String, String>{
                    'All': l10n.t('media_all'),
                    'Image': l10n.t('media_images'),
                    'Video': l10n.t('media_videos'),
                    'File': l10n.t('media_files'),
                  }.entries)
                    Padding(
                      padding: const EdgeInsets.only(right: 8),
                      child: ChoiceChip(
                        selected: _type == entry.key,
                        onSelected: (_) => _changeType(entry.key),
                        label: Text(entry.value),
                      ),
                    ),
                ],
              ),
            ),
          ),
          Divider(height: 1, color: colors.outlineVariant),
          Expanded(
            child: _loading
                ? const Center(child: CircularProgressIndicator())
                : _errorCode != null && _items.isEmpty
                    ? ErrorState(
                        message: l10n.error(_errorCode!),
                        retryLabel: l10n.t('common_retry'),
                        onRetry: () => unawaited(_load(reset: true)),
                      )
                    : _items.isEmpty
                        ? EmptyState(
                            message: l10n.t('chat_shared_media_empty'),
                            icon: Icons.photo_library_outlined,
                          )
                        : RefreshIndicator(
                            onRefresh: () => _load(reset: true),
                            child: _type == 'File'
                                ? ListView.separated(
                                    padding: const EdgeInsets.all(12),
                                    itemCount: _items.length + (_hasMore ? 1 : 0),
                                    separatorBuilder: (_, _) =>
                                        const SizedBox(height: 8),
                                    itemBuilder: (context, index) {
                                      if (index == _items.length) {
                                        return _buildLoadMore(l10n);
                                      }
                                      final item = _items[index];
                                      if (item.isEncrypted) {
                                        return _EncryptedMediaListTile(item: item);
                                      }
                                      return Card(
                                        child: ListTile(
                                          leading: Icon(
                                            Icons.insert_drive_file_outlined,
                                            color: colors.primary,
                                          ),
                                          title: Text(
                                            item.originalFilename ?? l10n.t('chat_file'),
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                            style: const TextStyle(
                                              fontWeight: FontWeight.w600,
                                            ),
                                          ),
                                          subtitle: Text(
                                            '${item.senderDisplayName} · ${MediaService.formatFileSize(item.sizeBytes)}',
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                          ),
                                          trailing: const Icon(Icons.download_outlined),
                                          onTap: () => unawaited(
                                            openExternalMediaUrl(context, item.url),
                                          ),
                                        ),
                                      );
                                    },
                                  )
                                : ListView(
                                    padding: const EdgeInsets.all(12),
                                    children: [
                                      GridView.builder(
                                        shrinkWrap: true,
                                        physics: const NeverScrollableScrollPhysics(),
                                        itemCount: _items.length,
                                        gridDelegate:
                                            const SliverGridDelegateWithFixedCrossAxisCount(
                                          crossAxisCount: 3,
                                          mainAxisSpacing: 6,
                                          crossAxisSpacing: 6,
                                        ),
                                        itemBuilder: (context, index) {
                                          final item = _items[index];
                                          if (item.isEncrypted) {
                                            return _EncryptedMediaGridTile(item: item);
                                          }
                                          if (item.isFile) {
                                            return InkWell(
                                              borderRadius: BorderRadius.circular(10),
                                              onTap: () => unawaited(
                                                openExternalMediaUrl(context, item.url),
                                              ),
                                              child: Container(
                                                padding: const EdgeInsets.all(8),
                                                decoration: BoxDecoration(
                                                  color: colors.surfaceContainerHighest,
                                                  borderRadius: BorderRadius.circular(10),
                                                  border: Border.all(
                                                    color: colors.outlineVariant,
                                                  ),
                                                ),
                                                child: Column(
                                                  mainAxisAlignment:
                                                      MainAxisAlignment.center,
                                                  children: [
                                                    Icon(
                                                      Icons.insert_drive_file_outlined,
                                                      color: colors.primary,
                                                    ),
                                                    const SizedBox(height: 4),
                                                    Text(
                                                      item.originalFilename ??
                                                          l10n.t('chat_file'),
                                                      maxLines: 2,
                                                      overflow: TextOverflow.ellipsis,
                                                      textAlign: TextAlign.center,
                                                      style: const TextStyle(fontSize: 10.5),
                                                    ),
                                                  ],
                                                ),
                                              ),
                                            );
                                          }

                                          if (item.isVideo) {
                                            final thumb = item.thumbnailUrl ??
                                                MediaService.deriveCloudinaryVideoThumbnail(
                                                  item.url,
                                                );
                                            return GestureDetector(
                                              onTap: () => unawaited(
                                                showVideoPlayerDialog(
                                                  context,
                                                  url: item.url,
                                                  title: item.originalFilename,
                                                ),
                                              ),
                                              child: ClipRRect(
                                                borderRadius: BorderRadius.circular(10),
                                                child: Container(
                                                  color: const Color(0xFF0F172A),
                                                  child: Stack(
                                                    fit: StackFit.expand,
                                                    children: [
                                                      if (thumb != null)
                                                        Image.network(
                                                          AppConfig.resolveMediaUrl(thumb),
                                                          fit: BoxFit.cover,
                                                          errorBuilder: (_, _, _) =>
                                                              const SizedBox.shrink(),
                                                        ),
                                                      const ColoredBox(
                                                        color: Color(0x44000000),
                                                      ),
                                                      const Center(
                                                        child: Icon(
                                                          Icons.play_circle_fill,
                                                          color: Colors.white,
                                                          size: 32,
                                                        ),
                                                      ),
                                                    ],
                                                  ),
                                                ),
                                              ),
                                            );
                                          }

                                          final imgIdx = imageUrls.indexOf(item.url);
                                          return GestureDetector(
                                            onTap: () => unawaited(
                                              showImageLightbox(
                                                context,
                                                urls: imageUrls,
                                                initialIndex: imgIdx < 0 ? 0 : imgIdx,
                                                caption: item.senderDisplayName,
                                              ),
                                            ),
                                            child: ClipRRect(
                                              borderRadius: BorderRadius.circular(10),
                                              child: Image.network(
                                                AppConfig.resolveMediaUrl(
                                                  item.thumbnailUrl ?? item.url,
                                                ),
                                                fit: BoxFit.cover,
                                                errorBuilder: (_, _, _) => Container(
                                                  color: colors.surfaceContainerHighest,
                                                  child: Icon(
                                                    Icons.broken_image_outlined,
                                                    color: colors.outline,
                                                  ),
                                                ),
                                              ),
                                            ),
                                          );
                                        },
                                      ),
                                      if (_hasMore) _buildLoadMore(l10n),
                                    ],
                                  ),
                          ),
          ),
        ],
      ),
    );
  }

  Widget _buildLoadMore(AppLocalizations l10n) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 12),
      child: Center(
        child: _loadingMore
            ? const CircularProgressIndicator(strokeWidth: 2)
            : TextButton(
                onPressed: () => unawaited(_load(reset: false)),
                child: Text(l10n.t('media_load_more')),
              ),
      ),
    );
  }

  Future<void> _hydrateE2eeMetadataIfNeeded(List<ConversationMediaItem> items) async {
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final missing = items.any(
      (i) => i.isEncrypted && e2ee.getAttachmentMeta(i.mediaId) == null,
    );
    if (!missing || !ref.read(e2eeControllerProvider).isReady) {
      return;
    }
    try {
      await e2ee.syncConversationKeys(widget.conversationId);
      final data = await ref.read(apiClientProvider).get(
        '/api/conversations/${widget.conversationId}/messages',
        query: {'limit': 60},
      );
      final page = PagedResult.fromJson(data, ChatMessage.fromJson);
      for (final msg in page.items) {
        if (msg.isEncrypted || E2eeCrypto.parseE2eeEnvelope(msg.content) != null) {
          await e2ee.decryptMessageContent(
            widget.conversationId,
            msg.content,
            isEncryptedHint: true,
          );
        }
      }
    } catch (_) {
      // Sẽ hiển thị trạng thái khóa nếu chưa giải mã được metadata.
    }
  }
}

class _EncryptedMediaListTile extends ConsumerWidget {
  const _EncryptedMediaListTile({required this.item});

  final ConversationMediaItem item;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final meta = e2ee.getAttachmentMeta(item.mediaId);

    return Card(
      child: ListTile(
        leading: Icon(Icons.lock_outline, color: colors.primary),
        title: Text(
          meta?.name ?? item.originalFilename ?? l10n.t('chat_file'),
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: const TextStyle(fontWeight: FontWeight.w600),
        ),
        subtitle: Text(
          '${item.senderDisplayName} · ${MediaService.formatFileSize(meta?.size ?? item.sizeBytes)}',
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        trailing: const Icon(Icons.download_outlined),
        onTap: () async {
          if (meta == null) {
            ScaffoldMessenger.of(context).showSnackBar(
              SnackBar(content: Text(l10n.t('e2ee_cannot_decrypt_media'))),
            );
            return;
          }
          try {
            final file = await e2ee.resolveDecryptedMediaFile(
              mediaId: item.mediaId,
              url: item.url,
              fallbackFileName: meta.name,
            );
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
      ),
    );
  }
}

class _EncryptedMediaGridTile extends ConsumerStatefulWidget {
  const _EncryptedMediaGridTile({required this.item});

  final ConversationMediaItem item;

  @override
  ConsumerState<_EncryptedMediaGridTile> createState() =>
      _EncryptedMediaGridTileState();
}

class _EncryptedMediaGridTileState extends ConsumerState<_EncryptedMediaGridTile> {
  File? _file;
  bool _failed = false;

  @override
  void initState() {
    super.initState();
    if (!widget.item.isFile) {
      unawaited(_resolve());
    }
  }

  Future<void> _resolve() async {
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final meta = e2ee.getAttachmentMeta(widget.item.mediaId);
    if (meta == null) {
      if (mounted) setState(() => _failed = true);
      return;
    }
    try {
      final f = await e2ee.resolveDecryptedMediaFile(
        mediaId: widget.item.mediaId,
        url: widget.item.url,
        fallbackFileName: meta.name,
      );
      if (mounted) setState(() => _file = f);
    } catch (_) {
      if (mounted) setState(() => _failed = true);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final e2ee = ref.read(e2eeControllerProvider.notifier);
    final meta = e2ee.getAttachmentMeta(widget.item.mediaId);

    if (widget.item.isFile || _failed) {
      return InkWell(
        borderRadius: BorderRadius.circular(10),
        onTap: () async {
          if (meta == null) {
            ScaffoldMessenger.of(context).showSnackBar(
              SnackBar(content: Text(l10n.t('e2ee_cannot_decrypt_media'))),
            );
            return;
          }
          try {
            final file = _file ??
                await e2ee.resolveDecryptedMediaFile(
                  mediaId: widget.item.mediaId,
                  url: widget.item.url,
                  fallbackFileName: meta.name,
                );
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
          padding: const EdgeInsets.all(8),
          decoration: BoxDecoration(
            color: colors.surfaceContainerHighest,
            borderRadius: BorderRadius.circular(10),
            border: Border.all(color: colors.outlineVariant),
          ),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Icon(Icons.lock_outline, color: colors.primary),
              const SizedBox(height: 4),
              Text(
                meta?.name ?? widget.item.originalFilename ?? l10n.t('chat_file'),
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                textAlign: TextAlign.center,
                style: const TextStyle(fontSize: 10.5),
              ),
            ],
          ),
        ),
      );
    }

    final file = _file;
    if (file == null) {
      return Container(
        decoration: BoxDecoration(
          color: colors.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(10),
        ),
        child: const Center(child: SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2))),
      );
    }

    if (widget.item.isVideo) {
      return GestureDetector(
        onTap: () => unawaited(
          showLocalVideoPlayerDialog(
            context,
            file: file,
            title: meta?.name ?? widget.item.originalFilename,
          ),
        ),
        child: ClipRRect(
          borderRadius: BorderRadius.circular(10),
          child: Container(
            color: const Color(0xFF0F172A),
            child: const Center(
              child: Icon(Icons.play_circle_fill, color: Colors.white, size: 32),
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
          caption: widget.item.senderDisplayName,
        ),
      ),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(10),
        child: Image.file(file, fit: BoxFit.cover),
      ),
    );
  }
}
