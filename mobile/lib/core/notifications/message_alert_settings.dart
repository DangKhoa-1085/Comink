import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../storage/preferences.dart';

/// Bật/tắt thông báo nổi khi có tin nhắn mới trên thiết bị, lưu vào SharedPreferences.
/// Mặc định đang bật (`true`).
final messageAlertSettingsProvider =
    NotifierProvider<MessageAlertSettingsController, bool>(
  MessageAlertSettingsController.new,
);

class MessageAlertSettingsController extends Notifier<bool> {
  static const String _key = 'comink.messageAlertsEnabled';

  @override
  bool build() {
    return ref.watch(sharedPreferencesProvider).getBool(_key) ?? true;
  }

  Future<void> setEnabled(bool enabled) async {
    await ref.read(sharedPreferencesProvider).setBool(_key, enabled);
    state = enabled;
  }
}
