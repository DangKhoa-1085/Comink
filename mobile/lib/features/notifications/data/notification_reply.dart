import 'dart:math';

import 'package:flutter/widgets.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import '../../../core/network/api_client.dart';
import '../../../core/storage/token_storage.dart';
import 'local_notifications.dart';

/// Gửi tin nhắn trả lời trực tiếp từ thanh thông báo.
///
/// Khi app đang tắt (`apiClient == null`), hàm tự tạo `ApiClient` từ `TokenStorage`;
/// interceptor của `ApiClient` sẽ tự làm mới access token bằng refresh token và thử lại request.
Future<bool> sendInlineReply({
  required String conversationId,
  required String content,
  ApiClient? apiClient,
}) async {
  final trimmed = content.trim();
  if (conversationId.isEmpty || trimmed.isEmpty) {
    return false;
  }

  final ownsClient = apiClient == null;
  final client = apiClient ?? ApiClient(TokenStorage());
  final clientMessageId =
      'reply-${DateTime.now().microsecondsSinceEpoch}-${Random().nextInt(1 << 20)}';

  try {
    await client.post(
      '/api/conversations/$conversationId/messages',
      data: {
        'clientMessageId': clientMessageId,
        'content': trimmed,
      },
    );
    return true;
  } catch (_) {
    return false;
  } finally {
    if (ownsClient) {
      client.close();
    }
  }
}

/// Callback nền của `flutter_local_notifications` khi người dùng bấm nút **Trả lời**
/// trên thanh thông báo lúc app đang tắt hoặc chạy ngầm.
@pragma('vm:entry-point')
Future<void> onBackgroundNotificationResponse(
  NotificationResponse response,
) async {
  WidgetsFlutterBinding.ensureInitialized();

  if (response.actionId != LocalNotifications.replyActionId) {
    return;
  }

  final text = response.input?.trim() ?? '';
  final payload = NotificationPayload.tryParse(response.payload);
  final conversationId = payload?.conversationId;
  if (text.isEmpty || conversationId == null || conversationId.isEmpty) {
    return;
  }

  final ok = await sendInlineReply(
    conversationId: conversationId,
    content: text,
  );
  if (ok) {
    try {
      await FlutterLocalNotificationsPlugin().cancel(
        id: trayNotificationId(payload!),
      );
    } catch (_) {
      // Bỏ qua nếu nền tảng không hỗ trợ hủy thông báo từ background isolate.
    }
  }
}
