import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:video_player/video_player.dart';

import '../../../core/config/app_config.dart';
import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/media_viewers.dart';
import '../../../core/widgets/states.dart';
import '../../media/data/media_service.dart';
import '../domain/call_format.dart';
import '../domain/call_models.dart';

/// Mở modal bottom sheet hiển thị, phát và tải xuống các bản ghi âm của một cuộc gọi.
Future<void> showCallRecordingsSheet(
  BuildContext context, {
  required String callId,
}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    showDragHandle: true,
    builder: (_) => _CallRecordingsSheet(callId: callId),
  );
}

class _CallRecordingsSheet extends ConsumerStatefulWidget {
  const _CallRecordingsSheet({required this.callId});

  final String callId;

  @override
  ConsumerState<_CallRecordingsSheet> createState() =>
      _CallRecordingsSheetState();
}

class _CallRecordingsSheetState extends ConsumerState<_CallRecordingsSheet> {
  List<CallRecording> _recordings = const [];
  bool _loading = true;
  String? _errorCode;

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _errorCode = null;
    });

    try {
      final data = await ref
          .read(apiClientProvider)
          .get('/api/calls/${widget.callId}/recordings');
      if (!mounted) {
        return;
      }
      final items = data is List
          ? data
              .whereType<Map>()
              .map(
                (item) => CallRecording.fromJson(item.cast<String, dynamic>()),
              )
              .toList(growable: false)
          : const <CallRecording>[];
      setState(() {
        _recordings = items;
        _loading = false;
      });
    } on ApiException catch (error) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorCode = error.code.isNotEmpty ? error.code : 'INTERNAL_ERROR';
        _loading = false;
      });
    } catch (_) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorCode = 'INTERNAL_ERROR';
        _loading = false;
      });
    }
  }

  String _formatDateTime(DateTime value) {
    final hh = value.hour.toString().padLeft(2, '0');
    final mm = value.minute.toString().padLeft(2, '0');
    final dd = value.day.toString().padLeft(2, '0');
    final mo = value.month.toString().padLeft(2, '0');
    return '$hh:$mm · $dd/$mo/${value.year}';
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final maxHeight = MediaQuery.sizeOf(context).height * 0.72;

    return ConstrainedBox(
      constraints: BoxConstraints(maxHeight: maxHeight),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Icon(Icons.graphic_eq_rounded, color: colors.primary),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    l10n.t('call_recordings_title'),
                    style: const TextStyle(
                      fontSize: 17,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
                IconButton(
                  onPressed: _loading ? null : _load,
                  tooltip: l10n.t('common_retry'),
                  icon: const Icon(Icons.refresh_rounded),
                ),
              ],
            ),
            const SizedBox(height: 8),
            Flexible(
              child: _buildBody(l10n, colors),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildBody(AppLocalizations l10n, ColorScheme colors) {
    if (_loading) {
      return const SizedBox(
        height: 160,
        child: Center(child: CircularProgressIndicator()),
      );
    }

    if (_errorCode != null) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 20),
        child: ErrorState(
          message: l10n.error(_errorCode),
          retryLabel: l10n.t('common_retry'),
          onRetry: _load,
        ),
      );
    }

    if (_recordings.isEmpty) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 20),
        child: EmptyState(
          icon: Icons.mic_none_rounded,
          message: l10n.t('call_recordings_empty'),
        ),
      );
    }

    return ListView.separated(
      shrinkWrap: true,
      itemCount: _recordings.length,
      separatorBuilder: (_, _) => const SizedBox(height: 10),
      itemBuilder: (context, index) {
        final rec = _recordings[index];
        final metaParts = <String>[_formatDateTime(rec.startedAt)];
        if (rec.durationSeconds != null && rec.durationSeconds! > 0) {
          metaParts.add(formatCallDuration(rec.durationSeconds!, l10n));
        }
        if (rec.sizeBytes != null && rec.sizeBytes! > 0) {
          metaParts.add(MediaService.formatFileSize(rec.sizeBytes!));
        }

        return Container(
          padding: const EdgeInsets.all(12),
          decoration: BoxDecoration(
            color: colors.surfaceContainerLow,
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: colors.outlineVariant),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      l10n.t('call_recordings_by', {
                        'name': rec.startedByDisplayName,
                      }),
                      style: const TextStyle(
                        fontWeight: FontWeight.w600,
                        fontSize: 14,
                      ),
                    ),
                  ),
                  Text(
                    rec.format.toUpperCase(),
                    style: TextStyle(
                      fontSize: 11,
                      fontWeight: FontWeight.w700,
                      color: colors.primary,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 2),
              Text(
                metaParts.join(' · '),
                style: TextStyle(
                  fontSize: 12,
                  color: colors.onSurfaceVariant,
                ),
              ),
              const SizedBox(height: 10),
              if (rec.isCompleted &&
                  rec.fileUrl != null &&
                  rec.fileUrl!.isNotEmpty)
                _RecordingAudioPlayer(url: rec.fileUrl!)
              else if (rec.isProcessing || rec.isRecording)
                Row(
                  children: [
                    const SizedBox(
                      width: 14,
                      height: 14,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        rec.isRecording
                            ? l10n.t('call_recording_active_by', {
                                'name': rec.startedByDisplayName,
                              })
                            : l10n.t('call_recording_processing'),
                        style: TextStyle(
                          fontSize: 13,
                          color: colors.onSurfaceVariant,
                        ),
                      ),
                    ),
                  ],
                )
              else
                Row(
                  children: [
                    Icon(
                      Icons.error_outline_rounded,
                      size: 16,
                      color: colors.error,
                    ),
                    const SizedBox(width: 6),
                    Expanded(
                      child: Text(
                        rec.errorMessage?.trim().isNotEmpty == true
                            ? rec.errorMessage!
                            : l10n.t('call_recording_failed'),
                        style: TextStyle(fontSize: 13, color: colors.error),
                      ),
                    ),
                  ],
                ),
            ],
          ),
        );
      },
    );
  }
}

class _RecordingAudioPlayer extends StatefulWidget {
  const _RecordingAudioPlayer({required this.url});

  final String url;

  @override
  State<_RecordingAudioPlayer> createState() => _RecordingAudioPlayerState();
}

class _RecordingAudioPlayerState extends State<_RecordingAudioPlayer> {
  VideoPlayerController? _controller;
  bool _initializing = false;
  bool _hasError = false;

  @override
  void dispose() {
    _controller?.removeListener(_onControllerTick);
    _controller?.dispose();
    super.dispose();
  }

  void _onControllerTick() {
    if (!mounted) {
      return;
    }
    setState(() {});
  }

  Future<void> _togglePlayPause() async {
    if (_initializing) {
      return;
    }
    var controller = _controller;
    if (controller == null) {
      setState(() {
        _initializing = true;
        _hasError = false;
      });
      final uri = Uri.tryParse(AppConfig.resolveMediaUrl(widget.url));
      if (uri == null) {
        setState(() {
          _initializing = false;
          _hasError = true;
        });
        return;
      }
      controller = VideoPlayerController.networkUrl(uri);
      _controller = controller;
      controller.addListener(_onControllerTick);
      try {
        await controller.initialize();
        await controller.play();
      } catch (_) {
        if (mounted) {
          setState(() => _hasError = true);
        }
      } finally {
        if (mounted) {
          setState(() => _initializing = false);
        }
      }
      return;
    }

    if (!controller.value.isInitialized) {
      return;
    }
    if (controller.value.isPlaying) {
      await controller.pause();
    } else {
      if (controller.value.position >= controller.value.duration &&
          controller.value.duration > Duration.zero) {
        await controller.seekTo(Duration.zero);
      }
      await controller.play();
    }
  }

  String _formatDuration(Duration value) {
    final total = value.inSeconds.clamp(0, 86400);
    final minutes = (total ~/ 60).toString().padLeft(2, '0');
    final seconds = (total % 60).toString().padLeft(2, '0');
    return '$minutes:$seconds';
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final controller = _controller;
    final initialized = controller != null && controller.value.isInitialized;
    final playing = initialized && controller.value.isPlaying;
    final position = initialized ? controller.value.position : Duration.zero;
    final duration = initialized ? controller.value.duration : Duration.zero;

    return Row(
      children: [
        IconButton.filledTonal(
          onPressed: _initializing ? null : _togglePlayPause,
          tooltip: playing
              ? l10n.t('call_recording_pause')
              : l10n.t('call_recording_play'),
          icon: _initializing
              ? const SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                )
              : Icon(playing ? Icons.pause_rounded : Icons.play_arrow_rounded),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (initialized)
                ClipRRect(
                  borderRadius: BorderRadius.circular(999),
                  child: VideoProgressIndicator(
                    controller,
                    allowScrubbing: true,
                    padding: const EdgeInsets.symmetric(vertical: 4),
                    colors: VideoProgressColors(
                      playedColor: colors.primary,
                      bufferedColor: colors.primary.withValues(alpha: 0.25),
                      backgroundColor: colors.surfaceContainerHighest,
                    ),
                  ),
                )
              else
                Container(
                  height: 5,
                  margin: const EdgeInsets.symmetric(vertical: 4),
                  decoration: BoxDecoration(
                    color: colors.surfaceContainerHighest,
                    borderRadius: BorderRadius.circular(999),
                  ),
                ),
              const SizedBox(height: 2),
              Text(
                _hasError
                    ? l10n.t('common_error')
                    : initialized
                        ? '${_formatDuration(position)} / ${_formatDuration(duration)}'
                        : l10n.t('call_recording_play'),
                style: TextStyle(
                  fontSize: 11,
                  color: _hasError ? colors.error : colors.onSurfaceVariant,
                ),
              ),
            ],
          ),
        ),
        const SizedBox(width: 6),
        IconButton(
          onPressed: () => unawaited(openExternalMediaUrl(context, widget.url)),
          tooltip: l10n.t('call_recordings_download'),
          icon: const Icon(Icons.download_rounded),
        ),
      ],
    );
  }
}
