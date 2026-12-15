import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';

class UserSessionItem {
  const UserSessionItem({
    required this.sessionId,
    required this.createdAt,
    required this.expiresAt,
    required this.isCurrent,
    this.deviceName,
    this.ipAddress,
  });

  final String sessionId;
  final String? deviceName;
  final String? ipAddress;
  final DateTime createdAt;
  final DateTime expiresAt;
  final bool isCurrent;

  factory UserSessionItem.fromJson(Map<String, dynamic> json) => UserSessionItem(
        sessionId: (json['sessionId'] ?? '').toString(),
        deviceName: json['deviceName']?.toString(),
        ipAddress: json['ipAddress']?.toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
        expiresAt: DateTime.tryParse((json['expiresAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
        isCurrent: json['isCurrent'] == true,
      );
}

final sessionsListProvider = FutureProvider.autoDispose<List<UserSessionItem>>((ref) async {
  final data = await ref.watch(apiClientProvider).get('/api/auth/sessions');
  if (data is! List) {
    return const [];
  }
  return data
      .whereType<Map>()
      .map((item) => UserSessionItem.fromJson(item.cast<String, dynamic>()))
      .toList(growable: false);
});

/// Màn hình quản lý các phiên đăng nhập đang hoạt động (`/settings/sessions`).
class SessionsPage extends ConsumerStatefulWidget {
  const SessionsPage({super.key});

  @override
  ConsumerState<SessionsPage> createState() => _SessionsPageState();
}

class _SessionsPageState extends ConsumerState<SessionsPage> {
  bool _busy = false;

  Future<void> _revokeOne(String sessionId) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      await ref.read(apiClientProvider).delete('/api/auth/sessions/$sessionId');
      ref.invalidate(sessionsListProvider);
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('sessions_revoked_one'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  Future<void> _revokeOthers() async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      final res = await ref.read(apiClientProvider).post('/api/auth/sessions/revoke-others');
      final count = (res is Map ? res['revokedCount'] : 0)?.toString() ?? '0';
      ref.invalidate(sessionsListProvider);
      if (mounted) {
        messenger.showSnackBar(
          SnackBar(content: Text(l10n.t('sessions_revoked_others', {'count': count}))),
        );
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final sessionsAsync = ref.watch(sessionsListProvider);

    return Scaffold(
      appBar: AppBar(title: Text(l10n.t('sessions_title'))),
      body: sessionsAsync.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (err, _) => Center(
          child: Text(l10n.error(err is ApiException ? err.code : null)),
        ),
        data: (items) {
          final hasOthers = items.any((s) => !s.isCurrent);
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Text(
                l10n.t('sessions_subtitle'),
                style: TextStyle(color: colors.onSurfaceVariant, fontSize: 13),
              ),
              if (hasOthers) ...[
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  onPressed: _busy ? null : _revokeOthers,
                  icon: const Icon(Icons.logout),
                  label: Text(l10n.t('sessions_revoke_others')),
                ),
              ],
              const SizedBox(height: 12),
              if (items.isEmpty)
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 32),
                  child: Center(child: Text(l10n.t('sessions_empty'))),
                )
              else
                ...items.map((session) {
                  final device = (session.deviceName?.trim().isNotEmpty ?? false)
                      ? session.deviceName!
                      : l10n.t('sessions_unknown_device');
                  final createdStr =
                      '${session.createdAt.day.toString().padLeft(2, '0')}/${session.createdAt.month.toString().padLeft(2, '0')}/${session.createdAt.year} ${session.createdAt.hour.toString().padLeft(2, '0')}:${session.createdAt.minute.toString().padLeft(2, '0')}';

                  return Card(
                    margin: const EdgeInsets.only(bottom: 10),
                    child: ListTile(
                      leading: Icon(
                        Icons.devices_outlined,
                        color: session.isCurrent ? colors.primary : colors.onSurfaceVariant,
                      ),
                      title: Row(
                        children: [
                          Expanded(
                            child: Text(
                              device,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 14),
                            ),
                          ),
                          if (session.isCurrent)
                            Container(
                              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                              decoration: BoxDecoration(
                                color: colors.primaryContainer,
                                borderRadius: BorderRadius.circular(99),
                              ),
                              child: Text(
                                l10n.t('sessions_current'),
                                style: TextStyle(
                                  fontSize: 11,
                                  fontWeight: FontWeight.w600,
                                  color: colors.onPrimaryContainer,
                                ),
                              ),
                            ),
                        ],
                      ),
                      subtitle: Text(
                        [
                          if (session.ipAddress?.isNotEmpty ?? false) session.ipAddress!,
                          createdStr,
                        ].join(' · '),
                        style: const TextStyle(fontSize: 12),
                      ),
                      trailing: session.isCurrent
                          ? null
                          : TextButton(
                              onPressed: _busy ? null : () => _revokeOne(session.sessionId),
                              child: Text(
                                l10n.t('sessions_revoke'),
                                style: TextStyle(color: colors.error),
                              ),
                            ),
                    ),
                  );
                }),
            ],
          );
        },
      ),
    );
  }
}
