import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'app.dart';
import 'core/config/app_config.dart';
import 'core/storage/preferences.dart';
import 'features/notifications/data/push_service.dart';

Future<void> main() async {
  final binding = WidgetsFlutterBinding.ensureInitialized();

  // Đăng ký Firebase và background handler sớm trước runApp để nhận push ngay cả khi app bị đóng/khởi chạy lại.
  if (!kIsWeb && AppConfig.firebaseConfigured) {
    try {
      if (Firebase.apps.isEmpty) {
        await Firebase.initializeApp(options: buildFirebaseOptions());
      }
      FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);
    } catch (error) {
      debugPrint('Không khởi tạo sớm được Firebase: $error');
    }
  }

  // Bật accessibility tree khi chạy web ở debug: giúp screen reader và công cụ
  // kiểm thử đọc được widget. Bản release không bật để tránh chi phí DOM.
  if (kDebugMode && kIsWeb) {
    binding.ensureSemantics();
  }

  final preferences = await SharedPreferences.getInstance();

  runApp(
    ProviderScope(
      overrides: [sharedPreferencesProvider.overrideWithValue(preferences)],
      child: const CominkApp(),
    ),
  );
}
