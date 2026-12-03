import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import 'notification_reply.dart';

/// Payload của thông báo: đủ dữ liệu để điều hướng khi người dùng bấm vào.
class NotificationPayload {
  const NotificationPayload({this.type, this.conversationId, this.callId});

  factory NotificationPayload.fromData(Map<String, dynamic> data) {
    return NotificationPayload(
      type: data['type']?.toString(),
      conversationId: data['conversationId']?.toString(),
      callId: data['callId']?.toString(),
    );
  }

  final String? type;
  final String? conversationId;
  final String? callId;

  Map<String, dynamic> toData() {
    return {
      if (type != null) 'type': type,
      if (conversationId != null) 'conversationId': conversationId,
      if (callId != null) 'callId': callId,
    };
  }

  String encode() => jsonEncode(toData());

  /// Trả về null nếu payload rỗng hoặc không phải JSON hợp lệ.
  static NotificationPayload? tryParse(String? raw) {
    if (raw == null || raw.isEmpty) {
      return null;
    }
    try {
      final decoded = jsonDecode(raw);
      if (decoded is Map) {
        return NotificationPayload.fromData(Map<String, dynamic>.from(decoded));
      }
    } on FormatException {
      return null;
    }
    return null;
  }
}

/// Cuộc gọi đến đã có màn hình cuộc gọi riêng nên không cần thêm thông báo khay.
bool shouldShowTrayNotification(NotificationPayload payload) {
  return payload.type != 'CallIncoming';
}

/// ID ổn định theo hội thoại: tin nhắn mới thay thế thông báo cũ thay vì xếp chồng.
int trayNotificationId(NotificationPayload payload) {
  final key = payload.conversationId ?? payload.type ?? 'comink';
  return key.hashCode & 0x7fffffff;
}

/// Hiển thị thông báo hệ thống.
///
/// Android không tự hiện thông báo FCM khi app đang mở (foreground) — service này bù
/// phần đó để tin nhắn/lời mời vẫn có thông báo trên khay (quyết định `docs/02`).
class LocalNotifications {
  LocalNotifications({FlutterLocalNotificationsPlugin? plugin})
    : _plugin = plugin ?? FlutterLocalNotificationsPlugin();

  /// Kênh mặc định mới (`_v2`) để Android gắn âm thanh `comink_marimba` thay vì giữ cache kênh cũ.
  static const String channelId = 'comink_messages_v2';
  static const String channelName = 'Tin nhắn';
  static const String channelDescription =
      'Thông báo tin nhắn, lời mời kết bạn và cuộc gọi đến của Comink';

  /// Kênh im lặng dùng khi app đang mở để tránh phát âm trùng với `MessageAlertOverlay`.
  static const String foregroundChannelId = 'comink_messages_foreground';
  static const String foregroundChannelName = 'Tin nhắn (khi đang mở app)';
  static const String foregroundChannelDescription =
      'Hiển thị thẻ thông báo trên khay mà không phát lại chuông khi app đang mở';

  static const String soundResourceName = 'comink_marimba';
  static const String replyActionId = 'reply_message';

  final FlutterLocalNotificationsPlugin _plugin;
  bool _initialized = false;
  void Function(NotificationPayload payload)? _onTap;
  Future<void> Function(NotificationPayload payload, String text)? _onReply;

  Future<void> initialize({
    void Function(NotificationPayload payload)? onTap,
    Future<void> Function(NotificationPayload payload, String text)? onReply,
  }) async {
    if (_initialized || kIsWeb) {
      return;
    }
    _onTap = onTap;
    _onReply = onReply;

    const settings = InitializationSettings(
      android: AndroidInitializationSettings('@mipmap/ic_launcher'),
      iOS: DarwinInitializationSettings(),
    );

    try {
      await _plugin.initialize(
        settings: settings,
        onDidReceiveNotificationResponse: _handleResponse,
        onDidReceiveBackgroundNotificationResponse:
            onBackgroundNotificationResponse,
      );

      if (defaultTargetPlatform == TargetPlatform.android) {
        final android = _plugin.resolvePlatformSpecificImplementation<
            AndroidFlutterLocalNotificationsPlugin>();
        if (android != null) {
          await android.createNotificationChannel(
            const AndroidNotificationChannel(
              channelId,
              channelName,
              description: channelDescription,
              importance: Importance.max,
              playSound: true,
              sound: RawResourceAndroidNotificationSound(soundResourceName),
              enableVibration: true,
            ),
          );
          await android.createNotificationChannel(
            const AndroidNotificationChannel(
              foregroundChannelId,
              foregroundChannelName,
              description: foregroundChannelDescription,
              importance: Importance.high,
              playSound: false,
              enableVibration: false,
            ),
          );
        }
      }

      // App được mở bằng cách bấm thông báo do plugin này tạo (khi app chưa chạy).
      final launch = await _plugin.getNotificationAppLaunchDetails();
      if (launch?.didNotificationLaunchApp ?? false) {
        final payload = NotificationPayload.tryParse(
          launch?.notificationResponse?.payload,
        );
        if (payload != null) {
          _onTap?.call(payload);
        }
      }

      _initialized = true;
    } catch (_) {
      // Môi trường test hoặc nền tảng desktop không đăng ký plugin → bỏ qua êm.
    }
  }

  void _handleResponse(NotificationResponse response) {
    final payload = NotificationPayload.tryParse(response.payload);
    if (payload == null) {
      return;
    }

    if (response.actionId == replyActionId) {
      final text = response.input?.trim() ?? '';
      if (text.isNotEmpty) {
        _onReply?.call(payload, text);
      }
      return;
    }

    _onTap?.call(payload);
  }

  Future<void> show({
    required NotificationPayload payload,
    required String title,
    required String body,
    bool silent = false,
    String replyActionLabel = 'Trả lời',
    String replyInputHint = 'Nhập tin nhắn...',
  }) async {
    if (!_initialized || kIsWeb) {
      return;
    }

    final canReply = payload.type == 'Message' &&
        payload.conversationId != null &&
        payload.conversationId!.isNotEmpty;

    final actions = canReply
        ? <AndroidNotificationAction>[
            AndroidNotificationAction(
              replyActionId,
              replyActionLabel,
              inputs: <AndroidNotificationActionInput>[
                AndroidNotificationActionInput(label: replyInputHint),
              ],
              showsUserInterface: false,
              cancelNotification: true,
              semanticAction: SemanticAction.reply,
            ),
          ]
        : null;

    final androidDetails = AndroidNotificationDetails(
      silent ? foregroundChannelId : channelId,
      silent ? foregroundChannelName : channelName,
      channelDescription:
          silent ? foregroundChannelDescription : channelDescription,
      importance: silent ? Importance.high : Importance.max,
      priority: Priority.high,
      playSound: !silent,
      sound: silent
          ? null
          : const RawResourceAndroidNotificationSound(soundResourceName),
      enableVibration: !silent,
      category: payload.type == 'Message'
          ? AndroidNotificationCategory.message
          : null,
      styleInformation: BigTextStyleInformation(body, contentTitle: title),
      actions: actions,
    );

    await _plugin.show(
      id: trayNotificationId(payload),
      title: title,
      body: body,
      notificationDetails: NotificationDetails(
        android: androidDetails,
        iOS: DarwinNotificationDetails(presentSound: !silent),
      ),
      payload: payload.encode(),
    );
  }

  Future<void> cancel(NotificationPayload payload) async {
    if (!_initialized || kIsWeb) {
      return;
    }
    await _plugin.cancel(id: trayNotificationId(payload));
  }
}
