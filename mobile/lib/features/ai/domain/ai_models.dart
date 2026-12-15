/// Dữ liệu trạng thái hạn mức và hội thoại Trợ lý Comink AI.
class AiQuota {
  const AiQuota({
    required this.isAvailable,
    required this.provider,
    required this.model,
    required this.usedToday,
    required this.dailyLimit,
    required this.remainingToday,
  });

  final bool isAvailable;
  final String provider;
  final String model;
  final int usedToday;
  final int dailyLimit;
  final int remainingToday;

  factory AiQuota.fromJson(Map<String, dynamic> json) => AiQuota(
        isAvailable: json['isAvailable'] == true,
        provider: (json['provider'] ?? '').toString(),
        model: (json['model'] ?? '').toString(),
        usedToday: (json['usedToday'] as num?)?.toInt() ?? 0,
        dailyLimit: (json['dailyLimit'] as num?)?.toInt() ?? 0,
        remainingToday: (json['remainingToday'] as num?)?.toInt() ?? 0,
      );
}

class AiConversationSummary {
  const AiConversationSummary({
    required this.id,
    required this.title,
    required this.createdAt,
    required this.updatedAt,
  });

  final String id;
  final String title;
  final DateTime createdAt;
  final DateTime updatedAt;

  factory AiConversationSummary.fromJson(Map<String, dynamic> json) =>
      AiConversationSummary(
        id: (json['id'] ?? '').toString(),
        title: (json['title'] ?? '').toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
        updatedAt: DateTime.tryParse((json['updatedAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
      );
}

class AiMessage {
  const AiMessage({
    required this.id,
    required this.role,
    required this.content,
    required this.createdAt,
  });

  final String id;
  final String role; // 'User' hoặc 'Assistant'
  final String content;
  final DateTime createdAt;

  bool get isUser => role.toLowerCase() == 'user';

  factory AiMessage.fromJson(Map<String, dynamic> json) => AiMessage(
        id: (json['id'] ?? '').toString(),
        role: (json['role'] ?? 'Assistant').toString(),
        content: (json['content'] ?? '').toString(),
        createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
            DateTime.now(),
      );
}

class SendAiChatResponse {
  const SendAiChatResponse({
    required this.conversation,
    required this.userMessage,
    required this.assistantMessage,
    required this.quota,
  });

  final AiConversationSummary conversation;
  final AiMessage userMessage;
  final AiMessage assistantMessage;
  final AiQuota quota;

  factory SendAiChatResponse.fromJson(Map<String, dynamic> json) => SendAiChatResponse(
        conversation: AiConversationSummary.fromJson(
          (json['conversation'] as Map).cast<String, dynamic>(),
        ),
        userMessage: AiMessage.fromJson(
          (json['userMessage'] as Map).cast<String, dynamic>(),
        ),
        assistantMessage: AiMessage.fromJson(
          (json['assistantMessage'] as Map).cast<String, dynamic>(),
        ),
        quota: AiQuota.fromJson(
          (json['quota'] as Map).cast<String, dynamic>(),
        ),
      );
}

class WritingAssistResponse {
  const WritingAssistResponse({
    required this.suggestedContent,
    required this.quota,
  });

  final String suggestedContent;
  final AiQuota quota;

  factory WritingAssistResponse.fromJson(Map<String, dynamic> json) =>
      WritingAssistResponse(
        suggestedContent: (json['suggestedContent'] ?? '').toString(),
        quota: AiQuota.fromJson((json['quota'] as Map).cast<String, dynamic>()),
      );
}

class SummarizeConversationResponse {
  const SummarizeConversationResponse({
    required this.conversationId,
    required this.summarizedMessageCount,
    required this.summary,
    required this.quota,
  });

  final String conversationId;
  final int summarizedMessageCount;
  final String summary;
  final AiQuota quota;

  factory SummarizeConversationResponse.fromJson(Map<String, dynamic> json) =>
      SummarizeConversationResponse(
        conversationId: (json['conversationId'] ?? '').toString(),
        summarizedMessageCount:
            (json['summarizedMessageCount'] as num?)?.toInt() ?? 0,
        summary: (json['summary'] ?? '').toString(),
        quota: AiQuota.fromJson((json['quota'] as Map).cast<String, dynamic>()),
      );
}
