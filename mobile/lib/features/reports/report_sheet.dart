import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/i18n/app_localizations.dart';
import '../../core/network/api_exception.dart';
import '../../core/network/providers.dart';

/// Mở hộp thoại báo cáo vi phạm cho Bài viết / Bình luận / Tin nhắn / Người dùng (`/api/reports`).
Future<void> showReportSheet(
  BuildContext context, {
  required String targetType,
  required String targetId,
}) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => _ReportSheet(targetType: targetType, targetId: targetId),
  );
}

class _ReportSheet extends ConsumerStatefulWidget {
  const _ReportSheet({required this.targetType, required this.targetId});

  final String targetType;
  final String targetId;

  @override
  ConsumerState<_ReportSheet> createState() => _ReportSheetState();
}

class _ReportSheetState extends ConsumerState<_ReportSheet> {
  static const _reasons = [
    ('Spam', 'report_reason_spam'),
    ('Harassment', 'report_reason_harassment'),
    ('Inappropriate', 'report_reason_inappropriate'),
    ('Misinformation', 'report_reason_misinformation'),
    ('Other', 'report_reason_other'),
  ];

  String _reason = 'Spam';
  final _descController = TextEditingController();
  bool _submitting = false;

  @override
  void dispose() {
    _descController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_submitting) return;
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);

    setState(() => _submitting = true);
    try {
      await ref.read(apiClientProvider).post(
        '/api/reports',
        data: {
          'targetType': widget.targetType,
          'targetId': widget.targetId,
          'reason': _reason,
          'description': _descController.text.trim().isEmpty
              ? null
              : _descController.text.trim(),
        },
      );
      if (mounted) {
        navigator.pop();
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('report_submitted'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _submitting = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;

    return Padding(
      padding: EdgeInsets.fromLTRB(16, 16, 16, 16 + bottomInset),
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              l10n.t('report_title'),
              style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            Text(
              l10n.t('report_reason_label'),
              style: Theme.of(context).textTheme.labelLarge,
            ),
            const SizedBox(height: 4),
            RadioGroup<String>(
              groupValue: _reason,
              onChanged: (value) {
                if (!_submitting && value != null) {
                  setState(() => _reason = value);
                }
              },
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: _reasons
                    .map(
                      (entry) => RadioListTile<String>(
                        dense: true,
                        contentPadding: EdgeInsets.zero,
                        value: entry.$1,
                        title: Text(l10n.t(entry.$2)),
                      ),
                    )
                    .toList(growable: false),
              ),
            ),
            const SizedBox(height: 8),
            TextField(
              controller: _descController,
              maxLines: 3,
              maxLength: 500,
              decoration: InputDecoration(
                labelText: l10n.t('report_desc_label'),
                hintText: l10n.t('report_desc_hint'),
                border: const OutlineInputBorder(),
              ),
            ),
            const SizedBox(height: 12),
            Row(
              mainAxisAlignment: MainAxisAlignment.end,
              children: [
                TextButton(
                  onPressed: _submitting ? null : () => Navigator.of(context).pop(),
                  child: Text(l10n.t('common_cancel')),
                ),
                const SizedBox(width: 8),
                FilledButton(
                  onPressed: _submitting ? null : _submit,
                  child: _submitting
                      ? const SizedBox(
                          height: 16,
                          width: 16,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : Text(l10n.t('report_submit')),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
