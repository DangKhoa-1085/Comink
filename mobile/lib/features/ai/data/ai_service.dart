import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_client.dart';
import '../../../core/network/providers.dart';
import '../domain/ai_models.dart';

final aiServiceProvider = Provider<AiService>((ref) {
  return AiService(ref.watch(apiClientProvider));
});

final aiQuotaProvider = FutureProvider<AiQuota>((ref) async {
  return ref.read(aiServiceProvider).getQuota();
});

final aiConversationsProvider = FutureProvider<List<AiConversationSummary>>((ref) async {
  return ref.read(aiServiceProvider).listConversations();
});

/// Dịch vụ gọi REST API cho Trợ lý Comink AI (`/api/ai/*`).
class AiService {
  AiService(this._api);

  final ApiClient _api;

  static const int maxAttachmentBytes = 10 * 1024 * 1024;

  Future<AiQuota> getQuota() async {
    final data = await _api.get('/api/ai/quota');
    return AiQuota.fromJson((data as Map).cast<String, dynamic>());
  }

  Future<List<AiConversationSummary>> listConversations() async {
    final data = await _api.get('/api/ai/conversations');
    if (data is! List) return const [];
    return data
        .whereType<Map<dynamic, dynamic>>()
        .map((item) => AiConversationSummary.fromJson(item.cast<String, dynamic>()))
        .toList(growable: false);
  }

  Future<List<AiMessage>> getMessages(String conversationId) async {
    final data = await _api.get('/api/ai/conversations/$conversationId/messages');
    if (data is! List) return const [];
    return data
        .whereType<Map<dynamic, dynamic>>()
        .map((item) => AiMessage.fromJson(item.cast<String, dynamic>()))
        .toList(growable: false);
  }

  Future<void> deleteConversation(String conversationId) async {
    await _api.delete('/api/ai/conversations/$conversationId');
  }

  Future<SendAiChatResponse> sendChat({
    String? conversationId,
    required String message,
    String? language,
    String? fileName,
    Uint8List? fileBytes,
  }) async {
    if (fileBytes != null && fileName != null) {
      final form = FormData.fromMap({
        'file': MultipartFile.fromBytes(fileBytes, filename: fileName),
        if (conversationId != null && conversationId.isNotEmpty)
          'conversationId': conversationId,
        if (message.trim().isNotEmpty) 'message': message.trim(),
        if (language != null && language.isNotEmpty) 'language': language,
      });
      final data = await _api.postMultipart('/api/ai/chat/with-file', form);
      return SendAiChatResponse.fromJson((data as Map).cast<String, dynamic>());
    }

    final data = await _api.post(
      '/api/ai/chat',
      data: {
        'conversationId': conversationId,
        'message': message.trim(),
        if (language != null && language.isNotEmpty) 'language': language,
      },
    );
    return SendAiChatResponse.fromJson((data as Map).cast<String, dynamic>());
  }

  Future<WritingAssistResponse> writingAssist({
    required String topic,
    String tone = 'Friendly',
    String? language,
  }) async {
    final data = await _api.post(
      '/api/ai/writing-assist',
      data: {
        'topic': topic.trim(),
        'tone': tone,
        if (language != null && language.isNotEmpty) 'language': language,
      },
    );
    return WritingAssistResponse.fromJson((data as Map).cast<String, dynamic>());
  }

  Future<SummarizeConversationResponse> summarizeConversation(
    String conversationId, {
    int messageCount = 50,
    String? language,
  }) async {
    final data = await _api.post(
      '/api/ai/summarize/$conversationId',
      data: {
        'messageCount': messageCount,
        if (language != null && language.isNotEmpty) 'language': language,
      },
    );
    return SummarizeConversationResponse.fromJson((data as Map).cast<String, dynamic>());
  }
}
