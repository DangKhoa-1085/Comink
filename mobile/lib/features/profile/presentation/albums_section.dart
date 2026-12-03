import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/config/app_config.dart';
import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/media_viewers.dart';
import '../../../core/widgets/states.dart';
import '../../media/data/media_service.dart';
import '../../media/domain/media_models.dart';
import '../data/albums_providers.dart';

/// Khối Album ảnh/video hiển thị trong trang Hồ sơ cá nhân hoặc Trang cá nhân công khai.
class AlbumsSection extends ConsumerWidget {
  const AlbumsSection({
    super.key,
    required this.userId,
    required this.isOwner,
  });

  final String userId;
  final bool isOwner;

  Future<void> _openCreateAlbum(BuildContext context, WidgetRef ref) async {
    final created = await _showAlbumFormDialog(context, ref, userId: userId);
    if (created && context.mounted) {
      final l10n = AppLocalizations.of(context);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(l10n.t('albums_created'))),
      );
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final albumsAsync = ref.watch(userAlbumsProvider(userId));

    return Card(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 14, 16, 14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Icon(Icons.photo_album_outlined, size: 19, color: colors.primary),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    l10n.t('albums_title'),
                    style: Theme.of(context).textTheme.titleSmall?.copyWith(
                          fontWeight: FontWeight.w700,
                        ),
                  ),
                ),
                if (isOwner)
                  FilledButton.tonalIcon(
                    onPressed: () => unawaited(_openCreateAlbum(context, ref)),
                    icon: const Icon(Icons.add, size: 17),
                    label: Text(l10n.t('albums_create')),
                  ),
              ],
            ),
            const SizedBox(height: 10),
            albumsAsync.when(
              data: (albums) {
                if (albums.isEmpty) {
                  return Padding(
                    padding: const EdgeInsets.symmetric(vertical: 10),
                    child: Text(
                      l10n.t('albums_empty'),
                      style: TextStyle(fontSize: 13, color: colors.onSurfaceVariant),
                    ),
                  );
                }

                return GridView.builder(
                  shrinkWrap: true,
                  physics: const NeverScrollableScrollPhysics(),
                  itemCount: albums.length,
                  gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                    crossAxisCount: 2,
                    mainAxisSpacing: 10,
                    crossAxisSpacing: 10,
                    childAspectRatio: 0.92,
                  ),
                  itemBuilder: (context, index) => _AlbumCard(
                    album: albums[index],
                    userId: userId,
                  ),
                );
              },
              loading: () => const Padding(
                padding: EdgeInsets.all(16),
                child: Center(child: CircularProgressIndicator()),
              ),
              error: (error, _) => ErrorState(
                message: l10n.error(error is ApiException ? error.code : 'INTERNAL_ERROR'),
                retryLabel: l10n.t('common_retry'),
                onRetry: () => ref.invalidate(userAlbumsProvider(userId)),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _AlbumCard extends StatelessWidget {
  const _AlbumCard({required this.album, required this.userId});

  final AlbumSummary album;
  final String userId;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;

    return InkWell(
      borderRadius: BorderRadius.circular(14),
      onTap: () => Navigator.of(context).push<void>(
        MaterialPageRoute<void>(
          builder: (_) => _AlbumDetailPage(albumId: album.id, ownerId: userId),
        ),
      ),
      child: DecoratedBox(
        decoration: BoxDecoration(
          color: colors.surfaceContainerLow,
          borderRadius: BorderRadius.circular(14),
          border: Border.all(color: colors.outlineVariant),
        ),
        child: ClipRRect(
          borderRadius: BorderRadius.circular(14),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(
                child: album.coverUrl != null && album.coverUrl!.isNotEmpty
                    ? Image.network(
                        AppConfig.resolveMediaUrl(album.coverUrl!),
                        fit: BoxFit.cover,
                        errorBuilder: (_, _, _) => Container(
                          color: colors.surfaceContainerHighest,
                          child: Icon(
                            Icons.photo_library_outlined,
                            color: colors.onSurfaceVariant,
                          ),
                        ),
                      )
                    : Container(
                        color: colors.surfaceContainerHighest,
                        child: Icon(
                          Icons.photo_library_outlined,
                          size: 34,
                          color: colors.onSurfaceVariant,
                        ),
                      ),
              ),
              Padding(
                padding: const EdgeInsets.fromLTRB(10, 8, 10, 8),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      album.title,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      l10n.t('albums_items_count', {'count': '${album.itemCount}'}),
                      style: TextStyle(fontSize: 11.5, color: colors.onSurfaceVariant),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _AlbumDetailPage extends ConsumerStatefulWidget {
  const _AlbumDetailPage({required this.albumId, required this.ownerId});

  final String albumId;
  final String ownerId;

  @override
  ConsumerState<_AlbumDetailPage> createState() => _AlbumDetailPageState();
}

class _AlbumDetailPageState extends ConsumerState<_AlbumDetailPage> {
  bool _uploading = false;

  Future<void> _addPhotos(AlbumDetail album) async {
    if (_uploading) {
      return;
    }
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);

    try {
      final files = await ImagePicker().pickMultiImage(imageQuality: 85, maxWidth: 1920);
      if (files.isEmpty || !mounted) {
        return;
      }

      setState(() => _uploading = true);
      final mediaIds = await ref.read(mediaServiceProvider).uploadAll(
            files,
            context: 'Album',
          );
      if (mediaIds.isNotEmpty) {
        await ref.read(apiClientProvider).post(
          '/api/albums/${album.id}/items',
          data: {'mediaIds': mediaIds},
        );
        ref.invalidate(albumDetailProvider(album.id));
        ref.invalidate(userAlbumsProvider(widget.ownerId));
        if (mounted) {
          messenger.showSnackBar(SnackBar(content: Text(l10n.t('albums_added'))));
        }
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } catch (_) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error('MEDIA_UPLOAD_FAILED'))));
      }
    } finally {
      if (mounted) {
        setState(() => _uploading = false);
      }
    }
  }

  Future<void> _addVideo(AlbumDetail album) async {
    if (_uploading) {
      return;
    }
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);

    try {
      final file = await ImagePicker().pickVideo(source: ImageSource.gallery);
      if (file == null || !mounted) {
        return;
      }
      setState(() => _uploading = true);
      final asset = await ref.read(mediaServiceProvider).upload(file, context: 'Album');
      await ref.read(apiClientProvider).post(
        '/api/albums/${album.id}/items',
        data: {
          'mediaIds': [asset.id],
        },
      );
      ref.invalidate(albumDetailProvider(album.id));
      ref.invalidate(userAlbumsProvider(widget.ownerId));
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('albums_added'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } catch (_) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error('MEDIA_UPLOAD_FAILED'))));
      }
    } finally {
      if (mounted) {
        setState(() => _uploading = false);
      }
    }
  }

  Future<void> _removeItem(AlbumDetail album, AlbumItem item) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref
          .read(apiClientProvider)
          .delete('/api/albums/${album.id}/items/${item.mediaId}');
      ref.invalidate(albumDetailProvider(album.id));
      ref.invalidate(userAlbumsProvider(widget.ownerId));
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(content: Text(l10n.t('albums_item_removed'))),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _deleteAlbum(AlbumDetail album) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final colors = Theme.of(context).colorScheme;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text(l10n.t('albums_delete')),
        content: Text(l10n.t('albums_delete_confirm', {'title': album.title})),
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
      await ref.read(apiClientProvider).delete('/api/albums/${album.id}');
      ref.invalidate(userAlbumsProvider(widget.ownerId));
      if (!mounted) {
        return;
      }
      Navigator.of(context).pop();
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('albums_deleted'))));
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
    final detailAsync = ref.watch(albumDetailProvider(widget.albumId));
    final detail = detailAsync.asData?.value;

    return Scaffold(
      appBar: AppBar(
        title: Text(detail?.title ?? l10n.t('albums_title')),
        shape: Border(bottom: BorderSide(color: colors.outlineVariant)),
        actions: [
          if (detail != null && detail.isMine)
            PopupMenuButton<String>(
              onSelected: (value) async {
                if (value == 'edit') {
                  final ok = await _showAlbumFormDialog(
                    context,
                    ref,
                    userId: widget.ownerId,
                    existing: detail,
                  );
                  if (ok && context.mounted) {
                    ScaffoldMessenger.of(context).showSnackBar(
                      SnackBar(content: Text(l10n.t('albums_updated'))),
                    );
                  }
                } else if (value == 'delete') {
                  await _deleteAlbum(detail);
                }
              },
              itemBuilder: (context) => [
                PopupMenuItem(value: 'edit', child: Text(l10n.t('albums_edit'))),
                PopupMenuItem(
                  value: 'delete',
                  child: Text(
                    l10n.t('albums_delete'),
                    style: TextStyle(color: colors.error),
                  ),
                ),
              ],
            ),
        ],
      ),
      body: detailAsync.when(
        data: (album) {
          final imageUrls = album.items
              .where((item) => item.isImage)
              .map((item) => item.url)
              .toList(growable: false);

          return RefreshIndicator(
            onRefresh: () async {
              ref.invalidate(albumDetailProvider(album.id));
              await ref.read(albumDetailProvider(album.id).future);
            },
            child: ListView(
              padding: const EdgeInsets.all(14),
              children: [
                if (album.description != null && album.description!.isNotEmpty) ...[
                  Text(
                    album.description!,
                    style: TextStyle(color: colors.onSurfaceVariant, height: 1.35),
                  ),
                  const SizedBox(height: 10),
                ],
                if (album.isMine) ...[
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      FilledButton.tonalIcon(
                        onPressed: _uploading ? null : () => unawaited(_addPhotos(album)),
                        icon: const Icon(Icons.add_photo_alternate_outlined, size: 18),
                        label: Text(l10n.t('albums_add_photo')),
                      ),
                      OutlinedButton.icon(
                        onPressed: _uploading ? null : () => unawaited(_addVideo(album)),
                        icon: const Icon(Icons.video_call_outlined, size: 18),
                        label: Text(l10n.t('albums_add_video')),
                      ),
                    ],
                  ),
                  if (_uploading)
                    const Padding(
                      padding: EdgeInsets.only(top: 10),
                      child: LinearProgressIndicator(),
                    ),
                  const SizedBox(height: 12),
                ],
                if (album.items.isEmpty)
                  Padding(
                    padding: const EdgeInsets.only(top: 32),
                    child: EmptyState(
                      message: l10n.t('albums_item_empty'),
                      icon: Icons.photo_library_outlined,
                    ),
                  )
                else
                  GridView.builder(
                    shrinkWrap: true,
                    physics: const NeverScrollableScrollPhysics(),
                    itemCount: album.items.length,
                    gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                      crossAxisCount: 3,
                      mainAxisSpacing: 6,
                      crossAxisSpacing: 6,
                    ),
                    itemBuilder: (context, index) {
                      final item = album.items[index];
                      return Stack(
                        fit: StackFit.expand,
                        children: [
                          if (item.isVideo)
                            GestureDetector(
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
                                      if (item.thumbnailUrl != null ||
                                          MediaService.deriveCloudinaryVideoThumbnail(
                                                item.url,
                                              ) !=
                                              null)
                                        Image.network(
                                          AppConfig.resolveMediaUrl(
                                            item.thumbnailUrl ??
                                                MediaService.deriveCloudinaryVideoThumbnail(
                                                  item.url,
                                                )!,
                                          ),
                                          fit: BoxFit.cover,
                                          errorBuilder: (_, _, _) =>
                                              const SizedBox.shrink(),
                                        ),
                                      const ColoredBox(color: Color(0x44000000)),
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
                            )
                          else
                            GestureDetector(
                              onTap: () {
                                final idx = imageUrls.indexOf(item.url);
                                unawaited(
                                  showImageLightbox(
                                    context,
                                    urls: imageUrls,
                                    initialIndex: idx < 0 ? 0 : idx,
                                    caption: album.title,
                                  ),
                                );
                              },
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
                            ),
                          if (album.isMine)
                            Positioned(
                              top: 4,
                              right: 4,
                              child: GestureDetector(
                                onTap: () => unawaited(_removeItem(album, item)),
                                child: Container(
                                  padding: const EdgeInsets.all(4),
                                  decoration: const BoxDecoration(
                                    color: Colors.black54,
                                    shape: BoxShape.circle,
                                  ),
                                  child: const Icon(
                                    Icons.close,
                                    size: 14,
                                    color: Colors.white,
                                  ),
                                ),
                              ),
                            ),
                        ],
                      );
                    },
                  ),
              ],
            ),
          );
        },
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (error, _) => ErrorState(
          message: l10n.error(error is ApiException ? error.code : 'INTERNAL_ERROR'),
          retryLabel: l10n.t('common_retry'),
          onRetry: () => ref.invalidate(albumDetailProvider(widget.albumId)),
        ),
      ),
    );
  }
}

Future<bool> _showAlbumFormDialog(
  BuildContext context,
  WidgetRef ref, {
  required String userId,
  AlbumDetail? existing,
}) async {
  final l10n = AppLocalizations.of(context);
  final titleCtrl = TextEditingController(text: existing?.title ?? '');
  final descCtrl = TextEditingController(text: existing?.description ?? '');
  var visibility = existing?.visibility ?? 'Friends';
  var saving = false;
  String? errorCode;

  final ok = await showDialog<bool>(
    context: context,
    builder: (dialogContext) => StatefulBuilder(
      builder: (context, setDialogState) {
        Future<void> submit() async {
          final title = titleCtrl.text.trim();
          final desc = descCtrl.text.trim();
          if (title.isEmpty) {
            setDialogState(() => errorCode = 'VALIDATION_FAILED');
            return;
          }

          setDialogState(() {
            saving = true;
            errorCode = null;
          });

          try {
            if (existing == null) {
              await ref.read(apiClientProvider).post(
                '/api/albums',
                data: {
                  'title': title,
                  if (desc.isNotEmpty) 'description': desc,
                  'visibility': visibility,
                },
              );
            } else {
              await ref.read(apiClientProvider).patch(
                '/api/albums/${existing.id}',
                data: {
                  'title': title,
                  'description': desc.isEmpty ? null : desc,
                  'visibility': visibility,
                },
              );
              ref.invalidate(albumDetailProvider(existing.id));
            }
            ref.invalidate(userAlbumsProvider(userId));
            if (dialogContext.mounted) {
              Navigator.of(dialogContext).pop(true);
            }
          } on ApiException catch (error) {
            setDialogState(() {
              saving = false;
              errorCode = error.code;
            });
          }
        }

        return AlertDialog(
          title: Text(existing == null ? l10n.t('albums_create') : l10n.t('albums_edit')),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextField(
                  controller: titleCtrl,
                  maxLength: 80,
                  decoration: InputDecoration(
                    labelText: l10n.t('albums_title_label'),
                    errorText: errorCode != null ? l10n.error(errorCode!) : null,
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: descCtrl,
                  minLines: 2,
                  maxLines: 3,
                  maxLength: 500,
                  decoration: InputDecoration(
                    labelText: l10n.t('albums_desc_label'),
                  ),
                ),
                const SizedBox(height: 8),
                DropdownButtonFormField<String>(
                  initialValue: visibility,
                  decoration: InputDecoration(labelText: l10n.t('feed_visibility')),
                  items: [
                    DropdownMenuItem(value: 'Public', child: Text(l10n.t('feed_public'))),
                    DropdownMenuItem(value: 'Friends', child: Text(l10n.t('feed_friends'))),
                    DropdownMenuItem(value: 'OnlyMe', child: Text(l10n.t('feed_only_me'))),
                  ],
                  onChanged: saving
                      ? null
                      : (value) => setDialogState(() => visibility = value ?? 'Friends'),
                ),
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: saving ? null : () => Navigator.of(dialogContext).pop(false),
              child: Text(l10n.t('common_cancel')),
            ),
            FilledButton(
              onPressed: saving ? null : submit,
              child: Text(l10n.t('common_save')),
            ),
          ],
        );
      },
    ),
  );

  titleCtrl.dispose();
  descCtrl.dispose();
  return ok == true;
}
