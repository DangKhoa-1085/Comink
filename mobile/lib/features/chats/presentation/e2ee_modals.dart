import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../data/e2ee_manager.dart';

/// Mở hộp thoại thiết lập / mở khóa / đặt lại mã PIN 6 chữ số E2EE.
/// Trả về `true` nếu kết thúc với khóa E2EE ở trạng thái `ready`.
Future<bool> showE2eePinDialog(
  BuildContext context, {
  required String userId,
  required bool isSetup,
}) async {
  final result = await showDialog<bool>(
    context: context,
    builder: (_) => _E2eePinDialog(userId: userId, isSetup: isSetup),
  );
  return result == true;
}

class _E2eePinDialog extends ConsumerStatefulWidget {
  const _E2eePinDialog({required this.userId, required this.isSetup});

  final String userId;
  final bool isSetup;

  @override
  ConsumerState<_E2eePinDialog> createState() => _E2eePinDialogState();
}

class _E2eePinDialogState extends ConsumerState<_E2eePinDialog> {
  final _pinController = TextEditingController();
  final _confirmController = TextEditingController();

  late String _mode; // 'setup' | 'unlock' | 'reset'
  bool _submitting = false;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _mode = widget.isSetup ? 'setup' : 'unlock';
  }

  @override
  void dispose() {
    _pinController.dispose();
    _confirmController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final l10n = AppLocalizations.of(context);
    final pin = _pinController.text.trim();
    if (!RegExp(r'^\d{6}$').hasMatch(pin)) {
      setState(() => _errorText = l10n.t('e2ee_pin_format_error'));
      return;
    }

    if ((_mode == 'setup' || _mode == 'reset') &&
        pin != _confirmController.text.trim()) {
      setState(() => _errorText = l10n.t('e2ee_pin_mismatch'));
      return;
    }

    setState(() {
      _submitting = true;
      _errorText = null;
    });

    final manager = ref.read(e2eeControllerProvider.notifier);
    final messenger = ScaffoldMessenger.of(context);
    try {
      if (_mode == 'setup') {
        await manager.setupWithPin(widget.userId, pin);
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('e2ee_setup_success'))));
      } else if (_mode == 'reset') {
        await manager.resetWithNewPin(widget.userId, pin);
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('e2ee_reset_success'))));
      } else {
        await manager.unlockWithPin(widget.userId, pin);
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('e2ee_unlock_success'))));
      }
      if (mounted) {
        Navigator.pop(context, true);
      }
    } on ApiException catch (error) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _errorText = l10n.error(error.code);
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _errorText = l10n.t(_mode == 'unlock' ? 'e2ee_unlock_failed' : 'e2ee_setup_failed');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;

    final title = switch (_mode) {
      'setup' => l10n.t('e2ee_setup_title'),
      'reset' => l10n.t('e2ee_reset_title'),
      _ => l10n.t('e2ee_unlock_title'),
    };
    final desc = switch (_mode) {
      'setup' => l10n.t('e2ee_setup_desc'),
      'reset' => l10n.t('e2ee_reset_desc'),
      _ => l10n.t('e2ee_unlock_desc'),
    };
    final submitLabel = switch (_mode) {
      'setup' => l10n.t('e2ee_setup_submit'),
      'reset' => l10n.t('e2ee_reset_submit'),
      _ => l10n.t('e2ee_unlock_submit'),
    };

    return AlertDialog(
      title: Row(
        children: [
          Icon(Icons.lock_outline, color: colors.primary),
          const SizedBox(width: 8),
          Expanded(child: Text(title, style: const TextStyle(fontSize: 17))),
        ],
      ),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              desc,
              style: TextStyle(fontSize: 13.5, color: colors.onSurfaceVariant),
            ),
            if (_mode == 'reset') ...[
              const SizedBox(height: 10),
              Container(
                padding: const EdgeInsets.all(10),
                decoration: BoxDecoration(
                  color: colors.errorContainer.withValues(alpha: 0.6),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Text(
                  l10n.t('e2ee_reset_warning'),
                  style: TextStyle(fontSize: 12.5, color: colors.onErrorContainer),
                ),
              ),
            ],
            const SizedBox(height: 12),
            TextField(
              controller: _pinController,
              keyboardType: TextInputType.number,
              obscureText: true,
              maxLength: 6,
              autofocus: true,
              enabled: !_submitting,
              decoration: InputDecoration(
                labelText: l10n.t('e2ee_pin_label'),
                errorText: _errorText,
              ),
            ),
            if (_mode == 'setup' || _mode == 'reset') ...[
              const SizedBox(height: 8),
              TextField(
                controller: _confirmController,
                keyboardType: TextInputType.number,
                obscureText: true,
                maxLength: 6,
                enabled: !_submitting,
                decoration: InputDecoration(
                  labelText: l10n.t('e2ee_confirm_pin_label'),
                ),
              ),
            ],
            if (!widget.isSetup) ...[
              const SizedBox(height: 6),
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton(
                  onPressed: _submitting
                      ? null
                      : () {
                          setState(() {
                            _errorText = null;
                            _confirmController.clear();
                            _mode = _mode == 'reset' ? 'unlock' : 'reset';
                          });
                        },
                  child: Text(
                    l10n.t(_mode == 'reset' ? 'e2ee_back_unlock' : 'e2ee_forgot_pin'),
                    style: const TextStyle(fontSize: 12.5),
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.pop(context, false),
          child: Text(l10n.t('common_cancel')),
        ),
        FilledButton(
          onPressed: _submitting ? null : _submit,
          child: _submitting
              ? const SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                )
              : Text(submitLabel),
        ),
      ],
    );
  }
}

/// Hiển thị bảng mã vân tay bảo mật E2EE của các thành viên trong hội thoại.
Future<void> showE2eeSafetySheet(
  BuildContext context, {
  required String conversationId,
}) async {
  await showModalBottomSheet<void>(
    context: context,
    useSafeArea: true,
    isScrollControlled: true,
    builder: (_) => _E2eeSafetySheet(conversationId: conversationId),
  );
}

class _E2eeSafetySheet extends ConsumerStatefulWidget {
  const _E2eeSafetySheet({required this.conversationId});

  final String conversationId;

  @override
  ConsumerState<_E2eeSafetySheet> createState() => _E2eeSafetySheetState();
}

class _E2eeSafetySheetState extends ConsumerState<_E2eeSafetySheet> {
  bool _loading = true;
  ConversationE2eeKeysDto? _keys;

  @override
  void initState() {
    super.initState();
    Future.microtask(_load);
  }

  Future<void> _load() async {
    final keys = await ref
        .read(e2eeControllerProvider.notifier)
        .syncConversationKeys(widget.conversationId, forceRefresh: true);
    if (!mounted) return;
    setState(() {
      _keys = keys;
      _loading = false;
    });
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final e2eeState = ref.watch(e2eeControllerProvider);
    final keys = _keys;

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 20),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              const Icon(Icons.verified_user_outlined, color: Color(0xFF059669)),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  l10n.t('e2ee_safety_title'),
                  style: const TextStyle(fontSize: 16.5, fontWeight: FontWeight.w700),
                ),
              ),
              IconButton(
                icon: const Icon(Icons.close),
                onPressed: () => Navigator.pop(context),
              ),
            ],
          ),
          Text(
            l10n.t('e2ee_safety_desc'),
            style: TextStyle(fontSize: 13, color: colors.onSurfaceVariant),
          ),
          const SizedBox(height: 12),
          if (_loading)
            const Padding(
              padding: EdgeInsets.all(24),
              child: Center(child: CircularProgressIndicator()),
            )
          else ...[
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              decoration: BoxDecoration(
                color: colors.surfaceContainerLow,
                borderRadius: BorderRadius.circular(10),
                border: Border.all(color: colors.outlineVariant),
              ),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      l10n.t('e2ee_key_version'),
                      style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13),
                    ),
                  ),
                  Text(
                    'v${keys?.currentKeyVersion ?? 0}',
                    style: TextStyle(
                      fontFamily: 'monospace',
                      fontWeight: FontWeight.w700,
                      color: colors.primary,
                    ),
                  ),
                ],
              ),
            ),
            if (e2eeState.fingerprint != null) ...[
              const SizedBox(height: 8),
              Text(
                '${l10n.t('common_you')}: ${e2eeState.fingerprint}',
                style: TextStyle(
                  fontFamily: 'monospace',
                  fontSize: 12,
                  color: colors.onSurfaceVariant,
                ),
              ),
            ],
            const SizedBox(height: 10),
            Flexible(
              child: ListView.separated(
                shrinkWrap: true,
                itemCount: keys?.members.length ?? 0,
                separatorBuilder: (_, _) => const Divider(height: 1),
                itemBuilder: (context, index) {
                  final member = keys!.members[index];
                  final hasKey = member.keyFingerprint != null &&
                      member.keyFingerprint!.isNotEmpty;
                  return ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(
                      member.displayName,
                      style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 14),
                    ),
                    subtitle: Text(
                      hasKey ? member.keyFingerprint! : l10n.t('e2ee_no_fingerprint'),
                      style: const TextStyle(fontFamily: 'monospace', fontSize: 12),
                    ),
                    trailing: Chip(
                      label: Text(
                        l10n.t(hasKey ? 'e2ee_member_ready' : 'e2ee_member_pending'),
                        style: const TextStyle(fontSize: 11.5),
                      ),
                    ),
                  );
                },
              ),
            ),
          ],
        ],
      ),
    );
  }
}
