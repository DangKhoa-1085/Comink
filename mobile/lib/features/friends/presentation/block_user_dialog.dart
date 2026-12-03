import 'package:flutter/material.dart';

import '../../../core/i18n/app_localizations.dart';

/// Hộp thoại xác nhận trước khi chặn người dùng (hủy kết bạn, hủy theo dõi 2 chiều,
/// ẩn bài viết/Locket và khóa nhắn tin/gọi điện).
Future<bool> showBlockUserConfirmDialog(
  BuildContext context, {
  required String displayName,
}) async {
  final l10n = AppLocalizations.of(context);
  final colors = Theme.of(context).colorScheme;

  final result = await showDialog<bool>(
    context: context,
    builder: (dialogContext) => AlertDialog(
      title: Text(l10n.t('block_confirm_title', {'name': displayName})),
      content: Text(l10n.t('block_confirm_desc', {'name': displayName})),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(dialogContext).pop(false),
          child: Text(l10n.t('common_cancel')),
        ),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: colors.error),
          onPressed: () => Navigator.of(dialogContext).pop(true),
          child: Text(l10n.t('block_confirm_submit')),
        ),
      ],
    ),
  );

  return result == true;
}
