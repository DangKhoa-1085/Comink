/// DTO cuộc gọi — khớp `CallDto`, `CallTokenDto` của backend (docs/05 mục 9).
class CallParticipant {
  const CallParticipant({
    required this.userId,
    required this.displayName,
    required this.status,
  });

  final String userId;
  final String displayName;
  final String status;

  factory CallParticipant.fromJson(Map<String, dynamic> json) => CallParticipant(
        userId: (json['userId'] ?? '').toString(),
        displayName: (json['displayName'] ?? '').toString(),
        status: (json['status'] ?? '').toString(),
      );
}

/// Trạng thái và thông tin một bản ghi âm cuộc gọi do backend/LiveKit Egress quản lý.
class CallRecording {
  const CallRecording({
    required this.id,
    required this.callId,
    required this.startedBy,
    required this.startedByDisplayName,
    required this.status,
    required this.format,
    required this.startedAt,
    this.fileUrl,
    this.durationSeconds,
    this.sizeBytes,
    this.endedAt,
    this.errorMessage,
  });

  final String id;
  final String callId;
  final String startedBy;
  final String startedByDisplayName;
  final String status;
  final String? fileUrl;
  final String format;
  final int? durationSeconds;
  final int? sizeBytes;
  final DateTime startedAt;
  final DateTime? endedAt;
  final String? errorMessage;

  bool get isRecording => status == 'Recording';
  bool get isProcessing => status == 'Processing';
  bool get isCompleted => status == 'Completed';
  bool get isFailed => status == 'Failed';
  bool get isActive => isRecording || isProcessing;

  factory CallRecording.fromJson(Map<String, dynamic> json) => CallRecording(
        id: (json['id'] ?? '').toString(),
        callId: (json['callId'] ?? '').toString(),
        startedBy: (json['startedBy'] ?? '').toString(),
        startedByDisplayName: (json['startedByDisplayName'] ?? '').toString(),
        status: (json['status'] ?? '').toString(),
        fileUrl: json['fileUrl']?.toString(),
        format: (json['format'] ?? 'mp4').toString(),
        durationSeconds:
            json['durationSeconds'] is int ? json['durationSeconds'] as int : null,
        sizeBytes: json['sizeBytes'] is int ? json['sizeBytes'] as int : null,
        startedAt:
            DateTime.tryParse((json['startedAt'] ?? '').toString())?.toLocal() ??
                DateTime.now(),
        endedAt: DateTime.tryParse((json['endedAt'] ?? '').toString())?.toLocal(),
        errorMessage: json['errorMessage']?.toString(),
      );
}

class CallInfo {
  const CallInfo({
    required this.id,
    required this.conversationId,
    required this.type,
    required this.status,
    required this.roomName,
    required this.initiatedBy,
    required this.participants,
    this.answeredAt,
    this.endedAt,
    this.durationSeconds,
    this.endReason,
    this.activeRecording,
    this.recordingCount = 0,
  });

  final String id;
  final String conversationId;
  final String type;
  final String status;
  final String roomName;
  final String initiatedBy;
  final List<CallParticipant> participants;
  final DateTime? answeredAt;
  final DateTime? endedAt;
  final int? durationSeconds;
  final String? endReason;
  final CallRecording? activeRecording;
  final int recordingCount;

  bool get isVideo => type == 'Video';
  bool get isInProgress => status == 'InProgress';
  bool get isTerminal =>
      const {'Completed', 'Declined', 'Cancelled', 'Missed', 'Failed'}.contains(status);

  factory CallInfo.fromJson(Map<String, dynamic> json) => CallInfo(
        id: (json['id'] ?? '').toString(),
        conversationId: (json['conversationId'] ?? '').toString(),
        type: (json['type'] ?? 'Audio').toString(),
        status: (json['status'] ?? '').toString(),
        roomName: (json['roomName'] ?? '').toString(),
        initiatedBy: (json['initiatedBy'] ?? '').toString(),
        participants: (json['participants'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => CallParticipant.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        answeredAt: DateTime.tryParse((json['answeredAt'] ?? '').toString())?.toLocal(),
        endedAt: DateTime.tryParse((json['endedAt'] ?? '').toString())?.toLocal(),
        durationSeconds: json['durationSeconds'] is int ? json['durationSeconds'] as int : null,
        endReason: json['endReason']?.toString(),
        activeRecording: json['activeRecording'] is Map
            ? CallRecording.fromJson(
                (json['activeRecording'] as Map).cast<String, dynamic>(),
              )
            : null,
        recordingCount:
            json['recordingCount'] is int ? json['recordingCount'] as int : 0,
      );
}

/// Người còn lại trong hội thoại 1–1 (lịch sử cuộc gọi — Ưu tiên 3).
class CallPeer {
  const CallPeer({
    required this.userId,
    required this.displayName,
    this.avatarUrl,
  });

  final String userId;
  final String displayName;
  final String? avatarUrl;

  factory CallPeer.fromJson(Map<String, dynamic> json) => CallPeer(
        userId: (json['userId'] ?? '').toString(),
        displayName: (json['displayName'] ?? '').toString(),
        avatarUrl: json['avatarUrl']?.toString(),
      );
}

/// Một dòng lịch sử cuộc gọi — khớp `CallSummaryDto` (docs/05 mục 9.8).
class CallSummary {
  const CallSummary({
    required this.id,
    required this.conversationId,
    required this.type,
    required this.status,
    required this.createdAt,
    required this.initiatedBy,
    required this.iWasInitiator,
    required this.myStatus,
    required this.isMissed,
    required this.conversationType,
    required this.initiatorDisplayName,
    this.endReason,
    this.durationSeconds,
    this.conversationTitle,
    this.peer,
    this.answeredAt,
    this.endedAt,
  });

  final String id;
  final String conversationId;
  final String type;
  final String status;
  final String? endReason;
  final DateTime createdAt;
  final int? durationSeconds;
  final String initiatedBy;
  final bool iWasInitiator;
  final String myStatus;
  final bool isMissed;
  final String conversationType;
  final String? conversationTitle;
  final CallPeer? peer;
  final String initiatorDisplayName;
  final DateTime? answeredAt;
  final DateTime? endedAt;

  bool get isVideo => type == 'Video';
  bool get isGroup => conversationType == 'Group';

  factory CallSummary.fromJson(Map<String, dynamic> json) => CallSummary(
        id: (json['id'] ?? '').toString(),
        conversationId: (json['conversationId'] ?? '').toString(),
        type: (json['type'] ?? 'Audio').toString(),
        status: (json['status'] ?? '').toString(),
        endReason: json['endReason']?.toString(),
        createdAt:
            DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
                DateTime.fromMillisecondsSinceEpoch(0),
        durationSeconds:
            json['durationSeconds'] is int ? json['durationSeconds'] as int : null,
        initiatedBy: (json['initiatedBy'] ?? '').toString(),
        iWasInitiator: json['iWasInitiator'] == true,
        myStatus: (json['myStatus'] ?? '').toString(),
        isMissed: json['isMissed'] == true,
        conversationType: (json['conversationType'] ?? 'Direct').toString(),
        conversationTitle: json['conversationTitle']?.toString(),
        peer: json['peer'] is Map
            ? CallPeer.fromJson(
                (json['peer'] as Map).cast<String, dynamic>(),
              )
            : null,
        initiatorDisplayName: (json['initiatorDisplayName'] ?? '').toString(),
        answeredAt:
            DateTime.tryParse((json['answeredAt'] ?? '').toString())?.toLocal(),
        endedAt: DateTime.tryParse((json['endedAt'] ?? '').toString())?.toLocal(),
      );
}

class CallToken {
  const CallToken({required this.url, required this.token, required this.roomName});

  final String url;
  final String token;
  final String roomName;

  factory CallToken.fromJson(Map<String, dynamic> json) => CallToken(
        url: (json['url'] ?? '').toString(),
        token: (json['token'] ?? '').toString(),
        roomName: (json['roomName'] ?? '').toString(),
      );
}

enum CallPhase { idle, incoming, outgoing, connecting, active, ended }

class CallState {
  const CallState({
    required this.phase,
    this.call,
    this.errorCode,
    this.micEnabled = true,
    this.cameraEnabled = false,
    this.recordingBusy = false,
    this.revision = 0,
    this.endedReason,
  });

  static const idle = CallState(phase: CallPhase.idle);

  final CallPhase phase;
  final CallInfo? call;
  final String? errorCode;
  final bool micEnabled;
  final bool cameraEnabled;
  final bool recordingBusy;
  final int revision;
  final String? endedReason;

  bool get isIdle => phase == CallPhase.idle;

  CallState copyWith({
    CallPhase? phase,
    CallInfo? call,
    String? errorCode,
    bool? micEnabled,
    bool? cameraEnabled,
    bool? recordingBusy,
    int? revision,
    String? endedReason,
    bool clearError = false,
  }) =>
      CallState(
        phase: phase ?? this.phase,
        call: call ?? this.call,
        errorCode: clearError ? null : (errorCode ?? this.errorCode),
        micEnabled: micEnabled ?? this.micEnabled,
        cameraEnabled: cameraEnabled ?? this.cameraEnabled,
        recordingBusy: recordingBusy ?? this.recordingBusy,
        revision: revision ?? this.revision,
        endedReason: endedReason ?? this.endedReason,
      );
}
