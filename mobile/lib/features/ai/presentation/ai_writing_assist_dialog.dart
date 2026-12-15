import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/i18n/locale_controller.dart';
import '../../../core/network/api_exception.dart';
import '../data/ai_service.dart';

/// Hộp thoại nhờ Comink AI gợi ý nội dung bài đăng trước khi đưa vào trình soạn thảo.
Future<String?> showAiWritingAssistDialog(BuildContext context, {String initialTopic = ''}) {
  return showDialog<String>(
    context: context,
    builder: (_) => _AiWritingAssistDialog(initialTopic: initialTopic),
  );
}

class _AiWritingAssistDialog extends ConsumerStatefulWidget {
  const _AiWritingAssistDialog({required this.initialTopic});

  final String initialTopic;

  @override
  ConsumerState<_AiWritingAssistDialog> createState() => _AiWritingAssistDialogState();
}

class _AiWritingAssistDialogState extends ConsumerState<_AiWritingAssistDialog> {
  late final TextEditingController _topicController;
  String _tone = 'Friendly';
  bool _loading = false;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _topicController = TextEditingController(text: widget.initialTopic);
  }

  @override
  void dispose() {
    _topicController.dispose();
    super.dispose();
  }

  Future<void> _generate() async {
    final l10n = AppLocalizations.of(context);
    final topic = _topicController.text.trim();
    if (topic.isEmpty) {
      setState(() => _errorText = l10n.t('ai_write_topic_hint'));
      return;
    }

    setState(() {
      _loading = true;
      _errorText = null;
    });

    try {
      final lang = ref.read(localeControllerProvider).languageCode;
      final res = await ref.read(aiServiceProvider).writingAssist(
            topic: topic,
            tone: _tone,
            language: lang,
          );
      ref.invalidate(aiQuotaProvider);
      if (mounted) {
        Navigator.pop(context, res.suggestedContent);
      }
    } on ApiException catch (error) {
      if (!mounted) return;
      setState(() {
        _loading = false;
        _errorText = l10n.error(error.code);
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;

    return AlertDialog(
      title: Row(
        children: [
          Icon(Icons.auto_awesome, color: colors.primary),
          const SizedBox(width: 8),
          Expanded(child: Text(l10n.t('ai_write_assist'))),
        ],
      ),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            controller: _topicController,
            minLines: 2,
            maxLines: 4,
            enabled: !_loading,
            decoration: InputDecoration(
              labelText: l10n.t('ai_write_topic'),
              hintText: l10n.t('ai_write_topic_hint'),
              errorText: _errorText,
            ),
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<String>(
            initialValue: _tone,
            decoration: InputDecoration(labelText: l10n.t('ai_write_tone')),
            items: [
              DropdownMenuItem(value: 'Friendly', child: Text(l10n.t('ai_write_tone_friendly'))),
              DropdownMenuItem(value: 'Professional', child: Text(l10n.t('ai_write_tone_academic'))),
              DropdownMenuItem(value: 'Concise', child: Text(l10n.t('ai_write_tone_concise'))),
            ],
            onChanged: _loading ? null : (v) => setState(() => _tone = v ?? 'Friendly'),
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: _loading ? null : () => Navigator.pop(context),
          child: Text(l10n.t('common_cancel')),
        ),
        FilledButton(
          onPressed: _loading ? null : _generate,
          child: _loading
              ? const SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                )
              : Text(l10n.t('ai_write_generate')),
        ),
      ],
    );
  }
}
