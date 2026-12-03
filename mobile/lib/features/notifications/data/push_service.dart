import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:permission_handler/permission_handler.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../../core/config/app_config.dart';
import '../../../core/i18n/app_localizations.dart';
import '../../../core/i18n/locale_controller.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../../core/notifications/message_alert_settings.dart';
import '../../../core/ui/app_keys.dart';
import '../../calls/data/call_controller.dart';
import '../../chats/data/chat_providers.dart';
import '../../../router/app_router.dart';
import 'local_notifications.dart';
import 'notification_providers.dart';
import 'notification_reply.dart';

/// Xử lý FCM ở background (không dùng ref/router).
@pragma('vm:entry-point')
Future<void> firebaseMessagingBackgroundHandler(RemoteMessage message) async {
  if (!AppConfig.firebaseConfigured) {
    return;
  }
  await Firebase.initializeApp(
    options: FirebaseOptions(
      apiKey: AppConfig.firebaseApiKey,
      appId: AppConfig.firebaseAppId,
      messagingSenderId: AppConfig.firebaseMessagingSenderId,
      projectId: AppConfig.firebaseProjectId,
      storageBucket: AppConfig.firebaseStorageBucket.isEmpty
          ? null
          : AppConfig.firebaseStorageBucket,
    ),
  );

  // Với data-only push cho tin nhắn mới, hiển thị heads-up có nút Trả lời nhanh và âm Mộc Cầm Ấm.
  if (message.data['type'] == 'Message' && message.notification == null) {
    final prefs = await SharedPreferences.getInstance();
    if (prefs.getBool('comink.messageAlertsEnabled') == false) {
      return;
    }
    final local = LocalNotifications();
    await local.initialize();
    await local.show(
      payload: NotificationPayload.fromData(message.data),
      title: message.data['title']?.toString() ?? 'Comink',
      body: message.data['body']?.toString() ?? '',
      silent: false,
    );
  }
}

/// Đăng ký token FCM, xin quyền thông báo và điều hướng khi bấm notification.
class PushService {
  PushService(this._ref, {LocalNotifications? localNotifications})
    : _localNotifications = localNotifications ?? LocalNotifications();

  final Ref _ref;
  final LocalNotifications _localNotifications;
  StreamSubscription<String>? _tokenSubscription;
  StreamSubscription<RemoteMessage>? _messageSubscription;
  StreamSubscription<RemoteMessage>? _openedSubscription;
  bool _started = false;
  String? _token;

  Future<void> start() async {
    if (!kIsWeb) {
      // Khởi tạo kênh thông báo ngay cả khi chưa cấu hình Firebase để kênh âm Mộc Cầm Ấm
      // luôn sẵn sàng trên thiết bị Android.
      await _localNotifications.initialize(
        onTap: _onLocalNotificationTap,
        onReply: _onInlineReply,
      );
    }

    if (_started || kIsWeb || !AppConfig.firebaseConfigured) {
      return;
    }

    try {
      await Firebase.initializeApp(
        options: FirebaseOptions(
          apiKey: AppConfig.firebaseApiKey,
          appId: AppConfig.firebaseAppId,
          messagingSenderId: AppConfig.firebaseMessagingSenderId,
          projectId: AppConfig.firebaseProjectId,
          storageBucket: AppConfig.firebaseStorageBucket.isEmpty
              ? null
              : AppConfig.firebaseStorageBucket,
        ),
      );
      FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);

      final messaging = FirebaseMessaging.instance;
      final settings = await messaging.requestPermission(
        alert: true,
        badge: true,
        sound: true,
      );
      if (settings.authorizationStatus == AuthorizationStatus.denied) {
        _showPermissionMessage();
        return;
      }
      if (defaultTargetPlatform == TargetPlatform.android) {
        final permission = await Permission.notification.request();
        if (!permission.isGranted) {
          _showPermissionMessage();
        }
      }

      _token = await _registerWithFirebase(messaging);
      if (_token != null) {
        await _register(_token!);
      }

      // Bật thông báo hệ thống cho tin nhắn/lời mời khi app đang mở (foreground).
      await _localNotifications.initialize(onTap: _onLocalNotificationTap);

      _tokenSubscription = messaging.onRegistered.listen((token) async {
        _token = token;
        await _register(token);
      });
      _messageSubscription = FirebaseMessaging.onMessage.listen(
        _onForegroundMessage,
      );
      _openedSubscription = FirebaseMessaging.onMessageOpenedApp.listen(
        _onMessageOpened,
      );

      final initial = await messaging.getInitialMessage();
      if (initial != null) {
        _onMessageOpened(initial);
      }

      _started = true;
    } catch (error) {
      debugPrint('Không khởi tạo được FCM: $error');
    }
  }

  Future<void> stop() async {
    await _tokenSubscription?.cancel();
    await _messageSubscription?.cancel();
    await _openedSubscription?.cancel();
    _tokenSubscription = null;
    _messageSubscription = null;
    _openedSubscription = null;
    _started = false;
  }

  /// Gọi trước khi đăng xuất (còn access token) để server ngừng gửi push.
  Future<void> unregister() async {
    final token = _token;
    if (token != null) {
      try {
        await _ref
            .read(apiClientProvider)
            .delete('/api/devices?token=${Uri.encodeQueryComponent(token)}');
      } on ApiException {
        // Bỏ qua — đăng xuất phía client vẫn phải thành công.
      }
    }
    _token = null;
    await stop();
  }

  /// Đăng ký FCM và chờ Firebase Installation ID đầu tiên.
  Future<String?> _registerWithFirebase(FirebaseMessaging messaging) async {
    final registered = messaging.onRegistered.first.timeout(
      const Duration(seconds: 20),
      onTimeout: () => '',
    );
    await messaging.register();
    final token = await registered;
    return token.isEmpty ? null : token;
  }

  Future<void> _register(String token) async {
    try {
      await _ref
          .read(apiClientProvider)
          .post(
            '/api/devices',
            data: {
              'pushToken': token,
              'platform': _platform,
              'deviceName': _deviceName,
            },
          );
    } on ApiException catch (error) {
      debugPrint('Không đăng ký được thiết bị push: ${error.code}');
    }
  }

  void _showPermissionMessage() {
    final context = scaffoldMessengerKey.currentContext;
    if (context == null) {
      return;
    }
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          AppLocalizations.of(context).t('notification_permission_denied'),
        ),
      ),
    );
  }

  Future<void> _onInlineReply(NotificationPayload payload, String text) async {
    final conversationId = payload.conversationId;
    if (conversationId == null || conversationId.isEmpty) {
      return;
    }

    final ok = await sendInlineReply(
      conversationId: conversationId,
      content: text,
      apiClient: _ref.read(apiClientProvider),
    );
    if (ok) {
      _ref.invalidate(conversationsProvider);
      _ref.invalidate(messagesProvider(conversationId));
      await _localNotifications.cancel(payload);
    }
  }

  void _onLocalNotificationTap(NotificationPayload payload) {
    _onOpenData(payload.toData());
  }

  void _onForegroundMessage(RemoteMessage message) {
    final data = message.data;
    _handleCallPush(data);

    final title = message.notification?.title ?? 'Comink';
    final body = message.notification?.body;
    final isMessage = data['type'] == 'Message';
    final conversationId = data['conversationId']?.toString();

    // Tin nhắn mới khi đang mở app đã được `MessageAlertOverlay` hiển thị banner riêng;
    // không hiện thêm SnackBar thô để tránh trùng lặp và giữ lọc hộp thoại ẩn/tắt chuông.
    if (!isMessage) {
      final messenger = scaffoldMessengerKey.currentState;
      if (messenger != null) {
        messenger.showSnackBar(
          SnackBar(
            content: Text(body == null || body.isEmpty ? title : '$title: $body'),
          ),
        );
      }
    }

    // Android không tự hiện thông báo FCM khi app đang mở → hiện qua local notifications
    // nếu người dùng không tắt cài đặt và không đang đứng ở đúng hội thoại đó.
    final payload = NotificationPayload.fromData(data);
    if (shouldShowTrayNotification(payload) &&
        (!isMessage || _shouldShowMessageTray(conversationId))) {
      final l10n = AppLocalizations(_ref.read(localeControllerProvider));
      unawaited(
        _localNotifications.show(
          payload: payload,
          title: title,
          body: body ?? '',
          // Khi app đang mở đã có `MessageAlertOverlay` phát âm thanh, nên khay chỉ hiện im lặng.
          silent: isMessage,
          replyActionLabel: l10n.t('notification_reply'),
          replyInputHint: l10n.t('notification_reply_hint'),
        ),
      );
    }

    if (isMessage && conversationId != null) {
      _ref.invalidate(conversationsProvider);
      _ref.invalidate(messagesProvider(conversationId));
    }
    _ref.invalidate(notificationsProvider);
  }

  bool _shouldShowMessageTray(String? conversationId) {
    if (!_ref.read(messageAlertSettingsProvider)) {
      return false;
    }
    if (conversationId == null || conversationId.isEmpty) {
      return true;
    }
    final currentPath =
        _ref.read(routerProvider).routerDelegate.currentConfiguration.uri.path;
    if (currentPath == '/chats/$conversationId') {
      return false;
    }

    final summaries = _ref.read(conversationsProvider).maybeWhen(
          data: (items) => items,
          orElse: () => null,
        );
    if (summaries != null) {
      final match = summaries.where((item) => item.id == conversationId).firstOrNull;
      if (match != null) {
        return !match.isHidden && !match.isMuted;
      }
      // Nếu danh sách đã tải mà không thấy hội thoại này → có thể là hộp thoại ẩn bằng PIN.
      return false;
    }
    return true;
  }

  void _onMessageOpened(RemoteMessage message) {
    _onOpenData(message.data);
  }

  void _onOpenData(Map<String, dynamic> data) {
    _handleCallPush(data);

    switch (data['type']) {
      case 'Message':
        final id = data['conversationId'];
        if (id != null) {
          _openConversation(id);
        }
      case 'FriendRequest':
      case 'FriendAccepted':
        _ref.read(routerProvider).go('/friends');
      case 'CallMissed':
        // Không còn màn hình lịch sử; mở hội thoại để xem bong bóng cuộc gọi nhỡ.
        final conversationId = data['conversationId'];
        _ref.read(routerProvider).go(
          conversationId == null
              ? '/notifications'
              : '/chats/$conversationId',
        );
      case 'CallIncoming':
        final callId = data['callId'];
        if (callId != null) {
          unawaited(
            _ref.read(callControllerProvider.notifier).openFromPush(callId),
          );
        }
    }
  }

  void _handleCallPush(Map<String, dynamic> data) {
    if (data['type'] != 'CallIncoming') {
      return;
    }
    final callId = data['callId'];
    if (callId != null) {
      unawaited(
        _ref.read(callControllerProvider.notifier).openFromPush(callId),
      );
    }
  }

  void _openConversation(String conversationId) {
    _ref.read(routerProvider).push('/chats/$conversationId');
  }

  String get _platform {
    if (kIsWeb) {
      return 'Web';
    }
    return defaultTargetPlatform == TargetPlatform.iOS ? 'iOS' : 'Android';
  }

  String get _deviceName {
    if (kIsWeb) {
      return 'Web';
    }
    return defaultTargetPlatform.name;
  }
}

final pushServiceProvider = Provider<PushService>((ref) {
  return PushService(ref);
});
