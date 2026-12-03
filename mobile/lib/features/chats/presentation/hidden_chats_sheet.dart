import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/widgets/app_avatar.dart';
import '../data/chat_providers.dart';
import '../domain/chat_models.dart';

final RegExp _pinRegex = RegExp(r'^\d{4}$');

/// Hộp thoại đặt mã PIN 4 chữ số lần đầu khi ẩn cuộc trò chuyện.
/// Trả về `true` nếu đã đặt PIN và ẩn hội thoại thành công.
Future<bool> showSetupPinAndHideDialog(
  BuildContext context,
  WidgetRef ref, {
  required String conversationId,
  required String conversationName,
}) async {
  final l10n = AppLocalizations.of(context);
  final pinController = TextEditingController();
  final confirmController = TextEditingController();
  String? errorText;
  var submitting = false;

  final result = await showDialog<bool>(
    context: context,
    builder: (dialogContext) => StatefulBuilder(
      builder: (context, setDialogState) {
        Future<void> submit() async {
          final pin = pinController.text.trim();
          final confirm = confirmController.text.trim();
          if (!_pinRegex.hasMatch(pin)) {
            setDialogState(() => errorText = l10n.t('chat_hidden_pin_format_err'));
            return;
          }
          if (pin != confirm) {
            setDialogState(() => errorText = l10n.t('chat_hidden_pin_mismatch'));
            return;
          }

          setDialogState(() {
            submitting = true;
            errorText = null;
          });
          try {
            await ref.read(apiClientProvider).put(
              '/api/conversations/$conversationId/hide',
              data: {'isHidden': true, 'pin': pin},
            );
            ref.invalidate(conversationsProvider);
            ref.invalidate(hiddenPinStatusProvider);
            ref.invalidate(conversationDetailProvider(conversationId));
            if (dialogContext.mounted) {
              Navigator.of(dialogContext).pop(true);
            }
          } on ApiException catch (error) {
            setDialogState(() {
              submitting = false;
              errorText = l10n.error(error.code);
            });
          }
        }

        return AlertDialog(
          title: Text(l10n.t('chat_hidden_setup_title')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                l10n.t('chat_hidden_setup_desc', {'name': conversationName}),
                style: TextStyle(
                  fontSize: 13,
                  color: Theme.of(context).colorScheme.onSurfaceVariant,
                ),
              ),
              const SizedBox(height: 12),
              TextField(
                controller: pinController,
                keyboardType: TextInputType.number,
                maxLength: 4,
                obscureText: true,
                inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                decoration: InputDecoration(
                  labelText: l10n.t('chat_hidden_pin_label'),
                  counterText: '',
                ),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: confirmController,
                keyboardType: TextInputType.number,
                maxLength: 4,
                obscureText: true,
                inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                onSubmitted: (_) => submitting ? null : submit(),
                decoration: InputDecoration(
                  labelText: l10n.t('chat_hidden_confirm_pin_label'),
                  counterText: '',
                ),
              ),
              if (errorText != null) ...[
                const SizedBox(height: 8),
                Text(
                  errorText!,
                  style: TextStyle(
                    fontSize: 12,
                    color: Theme.of(context).colorScheme.error,
                  ),
                ),
              ],
            ],
          ),
          actions: [
            TextButton(
              onPressed: submitting ? null : () => Navigator.of(dialogContext).pop(false),
              child: Text(l10n.t('common_cancel')),
            ),
            FilledButton(
              onPressed: submitting ? null : submit,
              child: Text(l10n.t('chat_hidden_setup_submit')),
            ),
          ],
        );
      },
    ),
  );

  pinController.dispose();
  confirmController.dispose();
  return result == true;
}

/// Bottom sheet mở khóa và quản lý các cuộc trò chuyện đã ẩn bằng mã PIN 4 chữ số.
Future<void> showHiddenChatsSheet(BuildContext context, WidgetRef ref) async {
  await showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => const _HiddenChatsSheet(),
  );
}

class _HiddenChatsSheet extends ConsumerStatefulWidget {
  const _HiddenChatsSheet();

  @override
  ConsumerState<_HiddenChatsSheet> createState() => _HiddenChatsSheetState();
}

class _HiddenChatsSheetState extends ConsumerState<_HiddenChatsSheet> {
  final _pinController = TextEditingController();
  bool _loading = false;
  bool _unlocked = false;
  String? _errorText;
  List<ConversationSummary> _items = const [];

  @override
  void dispose() {
    _pinController.dispose();
    super.dispose();
  }

  Future<void> _unlock() async {
    final l10n = AppLocalizations.of(context);
    final pin = _pinController.text.trim();
    if (!_pinRegex.hasMatch(pin)) {
      setState(() => _errorText = l10n.t('chat_hidden_pin_format_err'));
      return;
    }

    setState(() {
      _loading = true;
      _errorText = null;
    });
    try {
      final raw = await ref.read(apiClientProvider).post(
        '/api/conversations/hidden/unlock',
        data: {'pin': pin},
      );
      final list = (raw is List ? raw : const [])
          .whereType<Map>()
          .map((item) => ConversationSummary.fromJson(item.cast<String, dynamic>()))
          .toList(growable: false);
      if (!mounted) {
        return;
      }
      setState(() {
        _unlocked = true;
        _items = list;
        _loading = false;
      });
    } on ApiException catch (error) {
      if (!mounted) {
        return;
      }
      setState(() {
        _loading = false;
        _errorText = l10n.error(error.code);
      });
    }
  }

  Future<void> _unhide(ConversationSummary conversation) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(apiClientProvider).put(
        '/api/conversations/${conversation.id}/hide',
        data: {'isHidden': false},
      );
      ref.invalidate(conversationsProvider);
      ref.invalidate(hiddenPinStatusProvider);
      ref.invalidate(conversationDetailProvider(conversation.id));
      if (!mounted) {
        return;
      }
      setState(() {
        _items = _items.where((item) => item.id != conversation.id).toList(growable: false);
      });
      messenger.showSnackBar(
        SnackBar(content: Text(l10n.t('chat_action_unhidden_ok'))),
      );
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    }
  }

  Future<void> _openChangePinDialog() async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final currentCtrl = TextEditingController();
    final newCtrl = TextEditingController();
    final confirmCtrl = TextEditingController();
    String? dialogError;
    var saving = false;

    final changed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => StatefulBuilder(
        builder: (context, setDialogState) {
          Future<void> submit() async {
            final currentPin = currentCtrl.text.trim();
            final newPin = newCtrl.text.trim();
            final confirm = confirmCtrl.text.trim();
            if (!_pinRegex.hasMatch(currentPin) || !_pinRegex.hasMatch(newPin)) {
              setDialogState(() => dialogError = l10n.t('chat_hidden_pin_format_err'));
              return;
            }
            if (newPin != confirm) {
              setDialogState(() => dialogError = l10n.t('chat_hidden_pin_mismatch'));
              return;
            }

            setDialogState(() {
              saving = true;
              dialogError = null;
            });
            try {
              await ref.read(apiClientProvider).put(
                '/api/conversations/hidden/pin',
                data: {'currentPin': currentPin, 'newPin': newPin},
              );
              if (dialogContext.mounted) {
                Navigator.of(dialogContext).pop(true);
              }
            } on ApiException catch (error) {
              setDialogState(() {
                saving = false;
                dialogError = l10n.error(error.code);
              });
            }
          }

          return AlertDialog(
            title: Text(l10n.t('chat_hidden_change_pin')),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextField(
                  controller: currentCtrl,
                  keyboardType: TextInputType.number,
                  maxLength: 4,
                  obscureText: true,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: InputDecoration(
                    labelText: l10n.t('chat_hidden_current_pin'),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: newCtrl,
                  keyboardType: TextInputType.number,
                  maxLength: 4,
                  obscureText: true,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: InputDecoration(
                    labelText: l10n.t('chat_hidden_new_pin'),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: confirmCtrl,
                  keyboardType: TextInputType.number,
                  maxLength: 4,
                  obscureText: true,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: InputDecoration(
                    labelText: l10n.t('chat_hidden_confirm_pin_label'),
                    counterText: '',
                  ),
                ),
                if (dialogError != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    dialogError!,
                    style: TextStyle(
                      fontSize: 12,
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ],
              ],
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

    currentCtrl.dispose();
    newCtrl.dispose();
    confirmCtrl.dispose();

    if (changed == true && mounted) {
      messenger.showSnackBar(
        SnackBar(content: Text(l10n.t('chat_hidden_pin_changed'))),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final statusAsync = ref.watch(hiddenPinStatusProvider);
    final status = statusAsync.asData?.value;
    final hasPin = status?.hasPin ?? false;
    final hiddenCount = status?.hiddenCount ?? 0;

    return Padding(
      padding: EdgeInsets.only(
        bottom: MediaQuery.viewInsetsOf(context).bottom,
      ),
      child: ConstrainedBox(
        constraints: BoxConstraints(
          maxHeight: MediaQuery.sizeOf(context).height * 0.75,
        ),
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 20),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Icon(Icons.lock_outline, color: colors.primary),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      l10n.t('chat_hidden_title'),
                      style: Theme.of(context).textTheme.titleMedium?.copyWith(
                            fontWeight: FontWeight.w800,
                          ),
                    ),
                  ),
                  if (hasPin)
                    TextButton.icon(
                      onPressed: _openChangePinDialog,
                      icon: const Icon(Icons.key_outlined, size: 17),
                      label: Text(l10n.t('chat_hidden_change_pin')),
                    ),
                  IconButton(
                    onPressed: () => Navigator.of(context).pop(),
                    icon: const Icon(Icons.close),
                  ),
                ],
              ),
              const Divider(height: 16),
              if (statusAsync.isLoading && status == null)
                const Padding(
                  padding: EdgeInsets.all(24),
                  child: Center(child: CircularProgressIndicator()),
                )
              else if (!hasPin && hiddenCount == 0)
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 16),
                  child: Text(
                    l10n.t('chat_hidden_no_pin_hint'),
                    style: TextStyle(color: colors.onSurfaceVariant, height: 1.4),
                  ),
                )
              else if (!_unlocked) ...[
                Text(
                  l10n.t('chat_hidden_enter_pin_desc'),
                  style: TextStyle(color: colors.onSurfaceVariant, fontSize: 13),
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _pinController,
                        keyboardType: TextInputType.number,
                        maxLength: 4,
                        obscureText: true,
                        autofocus: true,
                        inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                        onSubmitted: (_) => _loading ? null : _unlock(),
                        decoration: InputDecoration(
                          labelText: l10n.t('chat_hidden_pin_label'),
                          counterText: '',
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    FilledButton(
                      onPressed: _loading ? null : _unlock,
                      child: _loading
                          ? const SizedBox(
                              width: 16,
                              height: 16,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : Text(l10n.t('chat_hidden_unlock')),
                    ),
                  ],
                ),
                if (_errorText != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    _errorText!,
                    style: TextStyle(fontSize: 12.5, color: colors.error),
                  ),
                ],
              ] else if (_items.isEmpty)
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 20),
                  child: Center(
                    child: Text(
                      l10n.t('chat_hidden_empty'),
                      style: TextStyle(color: colors.onSurfaceVariant),
                    ),
                  ),
                )
              else
                Flexible(
                  child: ListView.separated(
                    shrinkWrap: true,
                    itemCount: _items.length,
                    separatorBuilder: (_, _) => const SizedBox(height: 6),
                    itemBuilder: (context, index) {
                      final item = _items[index];
                      return Card(
                        child: ListTile(
                          leading: AppAvatar(
                            name: item.displayTitle,
                            url: item.avatarUrl,
                            radius: 20,
                          ),
                          title: Text(
                            item.displayTitle,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                          subtitle: item.unreadCount > 0
                              ? Text(
                                  '${item.unreadCount} ${l10n.t('chats_filter_unread').toLowerCase()}',
                                  style: TextStyle(
                                    color: colors.primary,
                                    fontWeight: FontWeight.w600,
                                  ),
                                )
                              : null,
                          trailing: OutlinedButton(
                            onPressed: () => _unhide(item),
                            child: Text(l10n.t('chat_hidden_unhide')),
                          ),
                          onTap: () {
                            Navigator.of(context).pop();
                            context.push('/chats/${item.id}');
                          },
                        ),
                      );
                    },
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
