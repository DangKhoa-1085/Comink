import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../data/profile_providers.dart';
import '../domain/my_profile.dart';

/// Màn hình cài đặt quyền riêng tư và trạng thái xác minh email (`/settings/privacy`).
class PrivacySettingsPage extends ConsumerStatefulWidget {
  const PrivacySettingsPage({super.key});

  @override
  ConsumerState<PrivacySettingsPage> createState() => _PrivacySettingsPageState();
}

class _PrivacySettingsPageState extends ConsumerState<PrivacySettingsPage> {
  bool _saving = false;

  Future<void> _updateSetting(Map<String, dynamic> patch) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _saving = true);
    try {
      await ref.read(apiClientProvider).patch('/api/users/me/settings', data: patch);
      ref.invalidate(myProfileProvider);
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('privacy_saved'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _saving = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final profileAsync = ref.watch(myProfileProvider);

    return Scaffold(
      appBar: AppBar(title: Text(l10n.t('privacy_title'))),
      body: profileAsync.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (err, _) => Center(
          child: Text(l10n.error(err is ApiException ? err.code : null)),
        ),
        data: (MyProfile profile) => ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(
              l10n.t('privacy_subtitle'),
              style: TextStyle(color: colors.onSurfaceVariant, fontSize: 13),
            ),
            const SizedBox(height: 12),
            if (!profile.emailConfirmed) ...[
              Card(
                color: colors.errorContainer.withValues(alpha: 0.5),
                child: ListTile(
                  leading: Icon(Icons.mark_email_unread_outlined, color: colors.error),
                  title: Text(l10n.t('auth_verify_email_title')),
                  subtitle: Text(profile.email),
                  trailing: FilledButton.tonal(
                    onPressed: () => context.push('/verify-email'),
                    child: Text(l10n.t('auth_verify_submit')),
                  ),
                ),
              ),
              const SizedBox(height: 12),
            ],
            _ScopeTile(
              title: l10n.t('privacy_profile_visibility'),
              value: profile.profileVisibility,
              options: const ['Everyone', 'Friends'],
              disabled: _saving,
              onChanged: (v) => _updateSetting({'profileVisibility': v}),
            ),
            _ScopeTile(
              title: l10n.t('privacy_default_post_visibility'),
              value: profile.defaultPostVisibility,
              options: const ['Public', 'Friends', 'OnlyMe'],
              disabled: _saving,
              isPostVisibility: true,
              onChanged: (v) => _updateSetting({'defaultPostVisibility': v}),
            ),
            _ScopeTile(
              title: l10n.t('privacy_who_can_message'),
              value: profile.whoCanMessage,
              options: const ['Everyone', 'Friends', 'Nobody'],
              disabled: _saving,
              onChanged: (v) => _updateSetting({'whoCanMessage': v}),
            ),
            _ScopeTile(
              title: l10n.t('privacy_who_can_call'),
              value: profile.whoCanCall,
              options: const ['Everyone', 'Friends', 'Nobody'],
              disabled: _saving,
              onChanged: (v) => _updateSetting({'whoCanCall': v}),
            ),
            const Divider(height: 24),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(l10n.t('privacy_show_online')),
              value: profile.showOnlineStatus,
              onChanged: _saving
                  ? null
                  : (v) => _updateSetting({'showOnlineStatus': v}),
            ),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(l10n.t('privacy_show_read')),
              value: profile.showReadReceipts,
              onChanged: _saving
                  ? null
                  : (v) => _updateSetting({'showReadReceipts': v}),
            ),
          ],
        ),
      ),
    );
  }
}

class _ScopeTile extends StatelessWidget {
  const _ScopeTile({
    required this.title,
    required this.value,
    required this.options,
    required this.disabled,
    required this.onChanged,
    this.isPostVisibility = false,
  });

  final String title;
  final String value;
  final List<String> options;
  final bool disabled;
  final bool isPostVisibility;
  final ValueChanged<String> onChanged;

  String _label(AppLocalizations l10n, String code) {
    if (isPostVisibility) {
      return switch (code) {
        'Public' => l10n.t('feed_visibility_public'),
        'OnlyMe' => l10n.t('feed_visibility_only_me'),
        _ => l10n.t('feed_visibility_friends'),
      };
    }
    return switch (code) {
      'Friends' => l10n.t('privacy_scope_friends'),
      'Nobody' => l10n.t('privacy_scope_nobody'),
      _ => l10n.t('privacy_scope_everyone'),
    };
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final selected = options.contains(value) ? value : options.first;

    return ListTile(
      contentPadding: EdgeInsets.zero,
      title: Text(title, style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w500)),
      trailing: DropdownButton<String>(
        value: selected,
        underline: const SizedBox.shrink(),
        items: options
            .map(
              (code) => DropdownMenuItem(
                value: code,
                child: Text(_label(l10n, code), style: const TextStyle(fontSize: 13)),
              ),
            )
            .toList(growable: false),
        onChanged: disabled ? null : (next) => next != null ? onChanged(next) : null,
      ),
    );
  }
}
