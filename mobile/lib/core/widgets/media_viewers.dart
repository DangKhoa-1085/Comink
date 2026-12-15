import 'dart:async';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';
import 'package:video_player/video_player.dart';

import '../../features/media/data/media_service.dart';
import '../config/app_config.dart';
import '../i18n/app_localizations.dart';

/// Mở trình xem ảnh toàn màn hình hỗ trợ thu phóng (`InteractiveViewer`) và vuốt chuyển ảnh.
Future<void> showImageLightbox(
  BuildContext context, {
  required List<String> urls,
  int initialIndex = 0,
  String? caption,
}) async {
  if (urls.isEmpty) {
    return;
  }

  final safeIndex = initialIndex.clamp(0, urls.length - 1);
  await Navigator.of(context, rootNavigator: true).push<void>(
    MaterialPageRoute<void>(
      fullscreenDialog: true,
      builder: (_) => _ImageLightboxPage(
        urls: urls,
        initialIndex: safeIndex,
        caption: caption,
      ),
    ),
  );
}

class _ImageLightboxPage extends StatefulWidget {
  const _ImageLightboxPage({
    required this.urls,
    required this.initialIndex,
    this.caption,
  });

  final List<String> urls;
  final int initialIndex;
  final String? caption;

  @override
  State<_ImageLightboxPage> createState() => _ImageLightboxPageState();
}

class _ImageLightboxPageState extends State<_ImageLightboxPage> {
  late final PageController _pageController;
  late int _currentIndex;

  @override
  void initState() {
    super.initState();
    _currentIndex = widget.initialIndex;
    _pageController = PageController(initialPage: widget.initialIndex);
  }

  @override
  void dispose() {
    _pageController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black87,
        foregroundColor: Colors.white,
        title: widget.urls.length > 1
            ? Text('${_currentIndex + 1} / ${widget.urls.length}')
            : null,
        actions: [
          IconButton(
            onPressed: () => openExternalMediaUrl(context, widget.urls[_currentIndex]),
            icon: const Icon(Icons.open_in_new),
          ),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: PageView.builder(
              controller: _pageController,
              itemCount: widget.urls.length,
              onPageChanged: (index) => setState(() => _currentIndex = index),
              itemBuilder: (context, index) => InteractiveViewer(
                minScale: 1,
                maxScale: 4,
                child: Center(
                  child: Image.network(
                    AppConfig.resolveMediaUrl(widget.urls[index]),
                    fit: BoxFit.contain,
                    loadingBuilder: (context, child, progress) {
                      if (progress == null) {
                        return child;
                      }
                      return const Center(
                        child: CircularProgressIndicator(color: Colors.white),
                      );
                    },
                    errorBuilder: (_, _, _) => const Center(
                      child: Icon(
                        Icons.broken_image_outlined,
                        color: Colors.white54,
                        size: 56,
                      ),
                    ),
                  ),
                ),
              ),
            ),
          ),
          if (widget.caption != null && widget.caption!.trim().isNotEmpty)
            SafeArea(
              top: false,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
                child: Text(
                  widget.caption!.trim(),
                  textAlign: TextAlign.center,
                  style: const TextStyle(color: Colors.white70, fontSize: 13.5),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

/// Mở trình xem ảnh toàn màn hình từ tệp cục bộ (đã giải mã E2EE).
Future<void> showLocalImageLightbox(
  BuildContext context, {
  required File file,
  String? caption,
}) async {
  await Navigator.of(context, rootNavigator: true).push<void>(
    MaterialPageRoute<void>(
      fullscreenDialog: true,
      builder: (_) => Scaffold(
        backgroundColor: Colors.black,
        appBar: AppBar(
          backgroundColor: Colors.black87,
          foregroundColor: Colors.white,
          title: caption != null && caption.isNotEmpty ? Text(caption) : null,
          actions: [
            IconButton(
              onPressed: () => openLocalMediaFile(context, file),
              icon: const Icon(Icons.open_in_new),
            ),
          ],
        ),
        body: InteractiveViewer(
          minScale: 1,
          maxScale: 4,
          child: Center(
            child: Image.file(file, fit: BoxFit.contain),
          ),
        ),
      ),
    ),
  );
}

/// Mở trình phát video toàn màn hình từ tệp cục bộ (đã giải mã E2EE).
Future<void> showLocalVideoPlayerDialog(
  BuildContext context, {
  required File file,
  String? title,
}) async {
  await Navigator.of(context, rootNavigator: true).push<void>(
    MaterialPageRoute<void>(
      fullscreenDialog: true,
      builder: (_) => _VideoPlayerPage(url: '', localFile: file, title: title),
    ),
  );
}

/// Mở tệp cục bộ đã giải mã bằng ứng dụng ngoài trên thiết bị.
Future<void> openLocalMediaFile(BuildContext context, File file) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  try {
    final launched = await launchUrl(
      Uri.file(file.path),
      mode: LaunchMode.externalApplication,
    );
    if (!launched && context.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('media_open_failed'))));
    }
  } catch (_) {
    if (context.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('media_open_failed'))));
    }
  }
}

/// Mở trình phát video toàn màn hình (`video_player`).
Future<void> showVideoPlayerDialog(
  BuildContext context, {
  required String url,
  String? title,
}) async {
  await Navigator.of(context, rootNavigator: true).push<void>(
    MaterialPageRoute<void>(
      fullscreenDialog: true,
      builder: (_) => _VideoPlayerPage(url: url, title: title),
    ),
  );
}

class _VideoPlayerPage extends StatefulWidget {
  const _VideoPlayerPage({required this.url, this.localFile, this.title});

  final String url;
  final File? localFile;
  final String? title;

  @override
  State<_VideoPlayerPage> createState() => _VideoPlayerPageState();
}

class _VideoPlayerPageState extends State<_VideoPlayerPage> {
  late final VideoPlayerController _controller;
  bool _initialized = false;
  bool _failed = false;
  bool _muted = false;

  @override
  void initState() {
    super.initState();
    _controller = widget.localFile != null
        ? VideoPlayerController.file(widget.localFile!)
        : VideoPlayerController.networkUrl(
            Uri.parse(AppConfig.resolveMediaUrl(widget.url)),
          );
    unawaited(_init());
  }

  Future<void> _init() async {
    try {
      await _controller.initialize();
      await _controller.setLooping(true);
      await _controller.play();
      _controller.addListener(_onTick);
      if (mounted) {
        setState(() => _initialized = true);
      }
    } catch (_) {
      if (mounted) {
        setState(() => _failed = true);
      }
    }
  }

  void _onTick() {
    if (mounted) {
      setState(() {});
    }
  }

  @override
  void dispose() {
    _controller.removeListener(_onTick);
    unawaited(_controller.dispose());
    super.dispose();
  }

  String _formatDuration(Duration duration) {
    final total = duration.inSeconds;
    final min = total ~/ 60;
    final sec = total % 60;
    return '$min:${sec.toString().padLeft(2, '0')}';
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black87,
        foregroundColor: Colors.white,
        title: Text(
          widget.title?.trim().isNotEmpty == true ? widget.title! : l10n.t('chat_video'),
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        actions: [
          if (widget.localFile != null)
            IconButton(
              tooltip: l10n.t('media_open_external'),
              onPressed: () => openLocalMediaFile(context, widget.localFile!),
              icon: const Icon(Icons.open_in_new),
            )
          else
            IconButton(
              tooltip: l10n.t('media_open_external'),
              onPressed: () => openExternalMediaUrl(context, widget.url),
              icon: const Icon(Icons.open_in_new),
            ),
        ],
      ),
      body: _failed
          ? Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(Icons.videocam_off_outlined, size: 52, color: Colors.white54),
                    const SizedBox(height: 12),
                    Text(
                      l10n.t('media_video_error'),
                      textAlign: TextAlign.center,
                      style: const TextStyle(color: Colors.white70),
                    ),
                    const SizedBox(height: 16),
                    FilledButton.icon(
                      onPressed: () => openExternalMediaUrl(context, widget.url),
                      icon: const Icon(Icons.open_in_new),
                      label: Text(l10n.t('media_open_external')),
                    ),
                  ],
                ),
              ),
            )
          : !_initialized
              ? const Center(child: CircularProgressIndicator(color: Colors.white))
              : Column(
                  children: [
                    Expanded(
                      child: GestureDetector(
                        onTap: () {
                          if (_controller.value.isPlaying) {
                            unawaited(_controller.pause());
                          } else {
                            unawaited(_controller.play());
                          }
                        },
                        child: Center(
                          child: AspectRatio(
                            aspectRatio: _controller.value.aspectRatio <= 0
                                ? 16 / 9
                                : _controller.value.aspectRatio,
                            child: Stack(
                              alignment: Alignment.center,
                              children: [
                                VideoPlayer(_controller),
                                if (!_controller.value.isPlaying)
                                  Container(
                                    width: 64,
                                    height: 64,
                                    decoration: const BoxDecoration(
                                      color: Colors.black54,
                                      shape: BoxShape.circle,
                                    ),
                                    child: const Icon(
                                      Icons.play_arrow,
                                      size: 38,
                                      color: Colors.white,
                                    ),
                                  ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    ),
                    SafeArea(
                      top: false,
                      child: Padding(
                        padding: const EdgeInsets.fromLTRB(16, 4, 16, 14),
                        child: Column(
                          children: [
                            VideoProgressIndicator(
                              _controller,
                              allowScrubbing: true,
                              colors: const VideoProgressColors(
                                playedColor: Color(0xFF0EA5E9),
                                bufferedColor: Colors.white30,
                                backgroundColor: Colors.white12,
                              ),
                            ),
                            const SizedBox(height: 8),
                            Row(
                              children: [
                                IconButton(
                                  onPressed: () {
                                    if (_controller.value.isPlaying) {
                                      unawaited(_controller.pause());
                                    } else {
                                      unawaited(_controller.play());
                                    }
                                  },
                                  icon: Icon(
                                    _controller.value.isPlaying
                                        ? Icons.pause
                                        : Icons.play_arrow,
                                    color: Colors.white,
                                  ),
                                ),
                                Text(
                                  '${_formatDuration(_controller.value.position)} / '
                                  '${_formatDuration(_controller.value.duration)}',
                                  style: const TextStyle(
                                    color: Colors.white70,
                                    fontSize: 12.5,
                                  ),
                                ),
                                const Spacer(),
                                IconButton(
                                  onPressed: () {
                                    final nextMuted = !_muted;
                                    setState(() => _muted = nextMuted);
                                    unawaited(_controller.setVolume(nextMuted ? 0 : 1));
                                  },
                                  icon: Icon(
                                    _muted ? Icons.volume_off : Icons.volume_up,
                                    color: Colors.white,
                                  ),
                                ),
                              ],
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

/// Mở liên kết tệp hoặc phương tiện bằng trình duyệt/ứng dụng ngoài.
Future<void> openExternalMediaUrl(BuildContext context, String url) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final uri = Uri.tryParse(AppConfig.resolveMediaUrl(url));
  if (uri == null) {
    messenger.showSnackBar(SnackBar(content: Text(l10n.t('media_open_failed'))));
    return;
  }

  try {
    final launched = await launchUrl(uri, mode: LaunchMode.externalApplication);
    if (!launched && context.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('media_open_failed'))));
    }
  } catch (_) {
    if (context.mounted) {
      messenger.showSnackBar(SnackBar(content: Text(l10n.t('media_open_failed'))));
    }
  }
}

/// Thẻ hiển thị video thu nhỏ kèm nút Play và thời lượng; chạm để mở trình phát video.
class VideoAttachmentCard extends StatelessWidget {
  const VideoAttachmentCard({
    super.key,
    required this.url,
    this.thumbnailUrl,
    this.durationSeconds,
    this.title,
    this.height = 170,
  });

  final String url;
  final String? thumbnailUrl;
  final double? durationSeconds;
  final String? title;
  final double height;

  String? _formatSeconds(double? seconds) {
    if (seconds == null || seconds <= 0) {
      return null;
    }
    final total = seconds.round();
    final min = total ~/ 60;
    final sec = total % 60;
    return '$min:${sec.toString().padLeft(2, '0')}';
  }

  @override
  Widget build(BuildContext context) {
    final durationText = _formatSeconds(durationSeconds);
    final thumb = thumbnailUrl ?? MediaService.deriveCloudinaryVideoThumbnail(url);

    return GestureDetector(
      onTap: () => unawaited(showVideoPlayerDialog(context, url: url, title: title)),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(12),
        child: Container(
          height: height,
          width: double.infinity,
          color: const Color(0xFF0F172A),
          child: Stack(
            fit: StackFit.expand,
            children: [
              if (thumb != null && thumb.isNotEmpty)
                Image.network(
                  AppConfig.resolveMediaUrl(thumb),
                  fit: BoxFit.cover,
                  errorBuilder: (_, _, _) => const SizedBox.shrink(),
                ),
              const ColoredBox(color: Color(0x44000000)),
              Center(
                child: Container(
                  width: 48,
                  height: 48,
                  decoration: const BoxDecoration(
                    color: Colors.black54,
                    shape: BoxShape.circle,
                  ),
                  child: const Icon(Icons.play_arrow, color: Colors.white, size: 30),
                ),
              ),
              if (durationText != null)
                Positioned(
                  right: 8,
                  bottom: 8,
                  child: Container(
                    padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                    decoration: BoxDecoration(
                      color: const Color(0xB3000000),
                      borderRadius: BorderRadius.circular(8),
                    ),
                    child: Text(
                      durationText,
                      style: const TextStyle(
                        color: Colors.white,
                        fontSize: 11,
                        fontWeight: FontWeight.w600,
                      ),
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

/// Thẻ hiển thị tệp đính kèm (PDF/Office/ZIP/TXT); chạm để mở tải về.
class FileAttachmentCard extends StatelessWidget {
  const FileAttachmentCard({
    super.key,
    required this.url,
    this.fileName,
    this.sizeBytes = 0,
    this.isMine = false,
  });

  final String url;
  final String? fileName;
  final int sizeBytes;
  final bool isMine;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final textColor = isMine ? Colors.white : colors.onSurface;
    final subColor = isMine ? Colors.white70 : colors.onSurfaceVariant;
    final label = fileName?.trim().isNotEmpty == true ? fileName! : l10n.t('chat_file');

    return InkWell(
      borderRadius: BorderRadius.circular(12),
      onTap: () => unawaited(openExternalMediaUrl(context, url)),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
        decoration: BoxDecoration(
          color: isMine
              ? Colors.white.withValues(alpha: 0.14)
              : colors.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(12),
          border: isMine ? null : Border.all(color: colors.outlineVariant),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              Icons.insert_drive_file_outlined,
              size: 22,
              color: isMine ? Colors.white : colors.primary,
            ),
            const SizedBox(width: 8),
            Flexible(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text(
                    label,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 13,
                      fontWeight: FontWeight.w600,
                      color: textColor,
                    ),
                  ),
                  if (sizeBytes > 0)
                    Text(
                      MediaService.formatFileSize(sizeBytes),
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
}
