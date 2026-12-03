import 'dart:async';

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

/// Màn hình quản lý kho ảnh, video và tệp cá nhân kèm thống kê dung lượng (`GET /api/media/me`).
class MyMediaPage extends ConsumerStatefulWidget {
  const MyMediaPage({super.key});

  @override
  ConsumerState<MyMediaPage> createState() => _MyMediaPageState();
}

class _MyMediaPageState extends ConsumerState<MyMediaPage> {
  String _type = 'All';
  bool _loading = true;
  bool _loadingMore = false;
  String? _errorCode;
  String? _nextCursor;
  bool _hasMore = false;
  MediaUsage? _usage;
  final List<MyMediaItem> _items = [];

  @override
  void initState() {
    super.initState();
    unawaited(_loadAll());
  }

  Future<void> _loadAll() async {
    await Future.wait([
      _loadUsage(),
      _loadList(reset: true),
    ]);
  }

  Future<void> _loadUsage() async {
    try {
      final raw = await ref.read(apiClientProvider).get('/api/media/me/usage');
      if (raw is Map && mounted) {
        setState(() {
          _usage = MediaUsage.fromJson(raw.cast<String, dynamic>());
        });
      }
    } on ApiException {
      // Thống kê dung lượng là phần phụ; nếu lỗi vẫn hiển thị danh sách tệp.
    }
  }

  Future<void> _loadList({required bool reset}) async {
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
        '/api/media/me',
        query: <String, dynamic>{
          'limit': 24,
          if (_type != 'All') 'type': _type,
          if (!reset && _nextCursor != null) 'cursor': _nextCursor,
        },
      );
      final page = PagedResult.fromJson(data, MyMediaItem.fromJson);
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

  Future<void> _deleteItem(MyMediaItem item) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final colors = Theme.of(context).colorScheme;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text(l10n.t('my_media_title')),
        content: Text(l10n.t('my_media_delete_confirm')),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: Text(l10n.t('common_cancel')),
          ),
          FilledButton(
            style: FilledButton.styleFrom(backgroundColor: colors.error),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: Text(l10n.t('albums_delete')),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) {
      return;
    }

    try {
      await ref.read(apiClientProvider).delete('/api/media/${item.id}');
      if (!mounted) {
        return;
      }
      setState(() {
        _items.removeWhere((entry) => entry.id == item.id);
      });
      unawaited(_loadUsage());
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('my_media_deleted'))));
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
    final imageUrls = _items
        .where((item) => item.isImage)
        .map((item) => item.url)
        .toList(growable: false);

    final usage = _usage;
    final usageRatio = (usage != null && usage.maxBytes > 0)
        ? (usage.totalBytes / usage.maxBytes).clamp(0.0, 1.0)
        : 0.0;

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.t('my_media_title')),
        shape: Border(bottom: BorderSide(color: colors.outlineVariant)),
      ),
      body: RefreshIndicator(
        onRefresh: _loadAll,
        child: ListView(
          padding: const EdgeInsets.all(14),
          children: [
            if (usage != null)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Row(
                        children: [
                          Icon(Icons.cloud_done_outlined, size: 18, color: colors.primary),
                          const SizedBox(width: 8),
                          Expanded(
                            child: Text(
                              l10n.t('my_media_storage'),
                              style: const TextStyle(fontWeight: FontWeight.w700),
                            ),
                          ),
                          Text(
                            '${MediaService.formatFileSize(usage.totalBytes)} / '
                            '${MediaService.formatFileSize(usage.maxBytes)}',
                            style: TextStyle(
                              fontSize: 12.5,
                              fontWeight: FontWeight.w600,
                              color: colors.primary,
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 8),
                      ClipRRect(
                        borderRadius: BorderRadius.circular(8),
                        child: LinearProgressIndicator(
                          value: usageRatio,
                          minHeight: 8,
                        ),
                      ),
                      const SizedBox(height: 8),
                      Text(
                        '${l10n.t('media_images')}: ${MediaService.formatFileSize(usage.imageBytes)} · '
                        '${l10n.t('media_videos')}: ${MediaService.formatFileSize(usage.videoBytes)} · '
                        '${l10n.t('media_files')}: ${MediaService.formatFileSize(usage.fileBytes)}',
                        style: TextStyle(fontSize: 11.5, color: colors.onSurfaceVariant),
                      ),
                    ],
                  ),
                ),
              ),
            const SizedBox(height: 10),
            SingleChildScrollView(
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
                        onSelected: (_) {
                          if (_type == entry.key) {
                            return;
                          }
                          setState(() => _type = entry.key);
                          unawaited(_loadList(reset: true));
                        },
                        label: Text(entry.value),
                      ),
                    ),
                ],
              ),
            ),
            const SizedBox(height: 10),
            if (_loading)
              const Padding(
                padding: EdgeInsets.all(32),
                child: Center(child: CircularProgressIndicator()),
              )
            else if (_errorCode != null && _items.isEmpty)
              ErrorState(
                message: l10n.error(_errorCode!),
                retryLabel: l10n.t('common_retry'),
                onRetry: () => unawaited(_loadList(reset: true)),
              )
            else if (_items.isEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 32),
                child: EmptyState(
                  message: l10n.t('my_media_empty'),
                  icon: Icons.folder_open_outlined,
                ),
              )
            else ...[
              for (final item in _items)
                Card(
                  margin: const EdgeInsets.only(bottom: 8),
                  child: ListTile(
                    onTap: () {
                      if (item.isVideo) {
                        unawaited(
                          showVideoPlayerDialog(
                            context,
                            url: item.url,
                            title: item.originalFilename,
                          ),
                        );
                      } else if (item.isFile) {
                        unawaited(openExternalMediaUrl(context, item.url));
                      } else {
                        final idx = imageUrls.indexOf(item.url);
                        unawaited(
                          showImageLightbox(
                            context,
                            urls: imageUrls,
                            initialIndex: idx < 0 ? 0 : idx,
                            caption: item.originalFilename,
                          ),
                        );
                      }
                    },
                    leading: _MediaLeading(item: item),
                    title: Text(
                      item.originalFilename ?? item.resourceType,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: Text(
                      '${item.context} · ${MediaService.formatFileSize(item.sizeBytes)}',
                      style: TextStyle(fontSize: 12, color: colors.onSurfaceVariant),
                    ),
                    trailing: IconButton(
                      icon: Icon(Icons.delete_outline, color: colors.error),
                      onPressed: () => unawaited(_deleteItem(item)),
                    ),
                  ),
                ),
              if (_hasMore)
                Center(
                  child: _loadingMore
                      ? const Padding(
                          padding: EdgeInsets.all(10),
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : TextButton(
                          onPressed: () => unawaited(_loadList(reset: false)),
                          child: Text(l10n.t('media_load_more')),
                        ),
                ),
            ],
          ],
        ),
      ),
    );
  }
}

class _MediaLeading extends StatelessWidget {
  const _MediaLeading({required this.item});

  final MyMediaItem item;

  @override
  Widget build(BuildContext context) {
    final colors = Theme.of(context).colorScheme;
    if (item.isFile) {
      return CircleAvatar(
        backgroundColor: colors.primaryContainer,
        child: Icon(Icons.insert_drive_file_outlined, color: colors.primary),
      );
    }

    final thumb = item.thumbnailUrl ??
        (item.isVideo
            ? MediaService.deriveCloudinaryVideoThumbnail(item.url)
            : item.url);

    return ClipRRect(
      borderRadius: BorderRadius.circular(8),
      child: SizedBox(
        width: 48,
        height: 48,
        child: Stack(
          fit: StackFit.expand,
          children: [
            if (thumb != null)
              Image.network(
                AppConfig.resolveMediaUrl(thumb),
                fit: BoxFit.cover,
                errorBuilder: (_, _, _) => Container(
                  color: colors.surfaceContainerHighest,
                  child: Icon(Icons.image_outlined, color: colors.outline),
                ),
              )
            else
              Container(color: const Color(0xFF0F172A)),
            if (item.isVideo)
              const ColoredBox(
                color: Color(0x44000000),
                child: Center(
                  child: Icon(Icons.play_arrow, color: Colors.white, size: 22),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
