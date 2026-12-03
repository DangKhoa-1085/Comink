import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';

const MethodChannel _soundChannel = MethodChannel('comink/sound');

/// Phát âm báo "Mộc Cầm Ấm" (`comink_marimba.wav`) thông qua kênh native Android khi đang mở app.
/// Trên nền tảng chưa hỗ trợ hoặc môi trường test sẽ bỏ qua êm để không ảnh hưởng luồng chat.
Future<void> playMessageAlertSound() async {
  if (kIsWeb) {
    return;
  }

  try {
    await _soundChannel.invokeMethod<void>('playMessageSound');
  } catch (_) {
    // Thiết bị hoặc môi trường unit test không gắn channel âm thanh → bỏ qua an toàn.
  }
}
