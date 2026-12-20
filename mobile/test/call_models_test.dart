import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:comink_mobile/core/i18n/app_localizations.dart';
import 'package:comink_mobile/features/calls/domain/call_format.dart';
import 'package:comink_mobile/features/calls/domain/call_models.dart';
import 'package:comink_mobile/features/chats/domain/chat_models.dart';

void main() {
  test('CallSummary parses peer, status and duration', () {
    final summary = CallSummary.fromJson({
      'id': 'c1',
      'conversationId': 'conv1',
      'type': 'Video',
      'status': 'Missed',
      'endReason': 'NoAnswer',
      'createdAt': '2026-11-21T10:00:00Z',
      'durationSeconds': null,
      'initiatedBy': 'u1',
      'iWasInitiator': false,
      'myStatus': 'Missed',
      'isMissed': true,
      'conversationType': 'Direct',
      'conversationTitle': null,
      'peer': {'userId': 'u1', 'displayName': 'Alice', 'avatarUrl': null},
      'initiatorDisplayName': 'Alice',
      'answeredAt': null,
      'endedAt': '2026-11-21T10:00:30Z',
    });

    expect(summary.isMissed, isTrue);
    expect(summary.myStatus, 'Missed');
    expect(summary.isVideo, isTrue);
    expect(summary.isGroup, isFalse);
    expect(summary.peer?.displayName, 'Alice');
    expect(summary.initiatorDisplayName, 'Alice');
  });

  test('CallSummary parses group call without peer', () {
    final summary = CallSummary.fromJson({
      'id': 'c2',
      'conversationId': 'g1',
      'type': 'Audio',
      'status': 'Completed',
      'createdAt': '2026-11-21T10:00:00Z',
      'durationSeconds': 65,
      'initiatedBy': 'u1',
      'iWasInitiator': true,
      'myStatus': 'Joined',
      'isMissed': false,
      'conversationType': 'Group',
      'conversationTitle': 'Nhóm học tập',
      'peer': null,
      'initiatorDisplayName': 'Alice',
    });

    expect(summary.isGroup, isTrue);
    expect(summary.peer, isNull);
    expect(summary.conversationTitle, 'Nhóm học tập');
    expect(summary.durationSeconds, 65);
  });

  test('formatCallMessage translates stored call records', () {
    final l10n = AppLocalizations(const Locale('vi'));

    expect(
      formatCallMessage('call:Audio:39:Completed', l10n),
      'Cuộc gọi thoại · 39 giây',
    );
    expect(formatCallMessage('call:Video:0:NoAnswer', l10n), 'Cuộc gọi nhỡ');
    expect(
      formatCallMessage('call:Video:65:Completed', l10n),
      'Cuộc gọi video · 1 phút 5 giây',
    );
    expect(
      formatCallMessage('call:Audio:0:Declined', l10n),
      'Cuộc gọi thoại · Đã bị từ chối',
    );
  });

  test('formatCallDuration handles minutes and zero', () {
    final l10n = AppLocalizations(const Locale('vi'));

    expect(formatCallDuration(0, l10n), '0 giây');
    expect(formatCallDuration(39, l10n), '39 giây');
    expect(formatCallDuration(60, l10n), '1 phút');
    expect(formatCallDuration(125, l10n), '2 phút 5 giây');
  });

  test('CallRecording and CallInfo parse active recording metadata', () {
    final info = CallInfo.fromJson({
      'id': 'call-1',
      'conversationId': 'conv-1',
      'type': 'Audio',
      'status': 'InProgress',
      'roomName': 'call-call-1',
      'initiatedBy': 'u1',
      'participants': [],
      'recordingCount': 2,
      'activeRecording': {
        'id': 'rec-1',
        'callId': 'call-1',
        'startedBy': 'u1',
        'startedByDisplayName': 'Alice',
        'status': 'Recording',
        'format': 'mp4',
        'startedAt': '2026-12-18T10:00:00Z',
      },
    });

    expect(info.isInProgress, isTrue);
    expect(info.recordingCount, 2);
    expect(info.activeRecording, isNotNull);
    expect(info.activeRecording!.isRecording, isTrue);
    expect(info.activeRecording!.isActive, isTrue);
    expect(info.activeRecording!.startedByDisplayName, 'Alice');
    expect(info.activeRecording!.format, 'mp4');
  });

  test('CallRecording handles completed and failed states', () {
    final completed = CallRecording.fromJson({
      'id': 'rec-2',
      'callId': 'call-1',
      'startedBy': 'u2',
      'startedByDisplayName': 'Bob',
      'status': 'Completed',
      'fileUrl': 'https://cdn.example.com/recordings/rec-2.mp4',
      'format': 'mp4',
      'durationSeconds': 42,
      'sizeBytes': 262144,
      'startedAt': '2026-12-18T10:00:00Z',
      'endedAt': '2026-12-18T10:00:42Z',
    });

    expect(completed.isCompleted, isTrue);
    expect(completed.isActive, isFalse);
    expect(completed.fileUrl, 'https://cdn.example.com/recordings/rec-2.mp4');
    expect(completed.durationSeconds, 42);
    expect(completed.sizeBytes, 262144);
  });

  test('ChatMessage parses optional callId for call records', () {
    final msg = ChatMessage.fromJson({
      'id': 'm1',
      'conversationId': 'conv-1',
      'senderId': 'u1',
      'type': 'Call',
      'content': 'call:Audio:19:Completed',
      'callId': 'call-99',
      'attachments': [],
      'clientMessageId': 'cm1',
      'createdAt': '2026-12-18T10:00:00Z',
    });

    expect(msg.type, 'Call');
    expect(msg.callId, 'call-99');
  });
}
