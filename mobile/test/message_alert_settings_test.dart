import 'package:comink_mobile/core/notifications/message_alert_settings.dart';
import 'package:comink_mobile/core/storage/preferences.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  test('MessageAlertSettingsController mặc định bật và lưu thay đổi vào SharedPreferences',
      () async {
    SharedPreferences.setMockInitialValues({});
    final prefs = await SharedPreferences.getInstance();

    final container = ProviderContainer(
      overrides: [
        sharedPreferencesProvider.overrideWithValue(prefs),
      ],
    );
    addTearDown(container.dispose);

    expect(container.read(messageAlertSettingsProvider), isTrue);

    await container.read(messageAlertSettingsProvider.notifier).setEnabled(false);
    expect(container.read(messageAlertSettingsProvider), isFalse);
    expect(prefs.getBool('comink.messageAlertsEnabled'), isFalse);

    await container.read(messageAlertSettingsProvider.notifier).setEnabled(true);
    expect(container.read(messageAlertSettingsProvider), isTrue);
    expect(prefs.getBool('comink.messageAlertsEnabled'), isTrue);
  });
}
