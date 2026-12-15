import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:path_provider/path_provider.dart';
import 'package:pointycastle/export.dart' as pc;

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import 'e2ee_crypto.dart';

enum E2eeStatus { idle, loading, needsSetup, needsUnlock, ready }

class E2eeState {
  const E2eeState({
    this.status = E2eeStatus.idle,
    this.userId,
    this.fingerprint,
    this.keyRevision = 0,
  });

  final E2eeStatus status;
  final String? userId;
  final String? fingerprint;
  final int keyRevision;

  bool get isReady => status == E2eeStatus.ready;

  E2eeState copyWith({
    E2eeStatus? status,
    String? userId,
    String? fingerprint,
    int? keyRevision,
    bool clearFingerprint = false,
  }) {
    return E2eeState(
      status: status ?? this.status,
      userId: userId ?? this.userId,
      fingerprint: clearFingerprint ? null : (fingerprint ?? this.fingerprint),
      keyRevision: keyRevision ?? this.keyRevision,
    );
  }
}

class UserE2eeKeyDto {
  const UserE2eeKeyDto({
    required this.userId,
    required this.publicKeyJwk,
    required this.encryptedPrivateKey,
    required this.keySalt,
    required this.keyIv,
    required this.kdfIterations,
    required this.keyFingerprint,
  });

  final String userId;
  final String publicKeyJwk;
  final String encryptedPrivateKey;
  final String keySalt;
  final String keyIv;
  final int kdfIterations;
  final String keyFingerprint;

  factory UserE2eeKeyDto.fromJson(Map<String, dynamic> json) => UserE2eeKeyDto(
        userId: (json['userId'] ?? '').toString(),
        publicKeyJwk: (json['publicKeyJwk'] ?? '').toString(),
        encryptedPrivateKey: (json['encryptedPrivateKey'] ?? '').toString(),
        keySalt: (json['keySalt'] ?? '').toString(),
        keyIv: (json['keyIv'] ?? '').toString(),
        kdfIterations: (json['kdfIterations'] as num?)?.toInt() ?? E2eeCrypto.defaultKdfIterations,
        keyFingerprint: (json['keyFingerprint'] ?? '').toString(),
      );
}

class ConversationKeyEnvelopeDto {
  const ConversationKeyEnvelopeDto({
    required this.keyVersion,
    required this.wrappedKey,
    required this.wrapIv,
    required this.senderPublicKeyJwk,
  });

  final int keyVersion;
  final String wrappedKey;
  final String wrapIv;
  final String senderPublicKeyJwk;

  factory ConversationKeyEnvelopeDto.fromJson(Map<String, dynamic> json) =>
      ConversationKeyEnvelopeDto(
        keyVersion: (json['keyVersion'] as num?)?.toInt() ?? 0,
        wrappedKey: (json['wrappedKey'] ?? '').toString(),
        wrapIv: (json['wrapIv'] ?? '').toString(),
        senderPublicKeyJwk: (json['senderPublicKeyJwk'] ?? '').toString(),
      );
}

class ConversationMemberKeyDto {
  const ConversationMemberKeyDto({
    required this.userId,
    required this.displayName,
    this.publicKeyJwk,
    this.keyFingerprint,
    required this.hasCurrentKeyEnvelope,
  });

  final String userId;
  final String displayName;
  final String? publicKeyJwk;
  final String? keyFingerprint;
  final bool hasCurrentKeyEnvelope;

  factory ConversationMemberKeyDto.fromJson(Map<String, dynamic> json) =>
      ConversationMemberKeyDto(
        userId: (json['userId'] ?? '').toString(),
        displayName: (json['displayName'] ?? '').toString(),
        publicKeyJwk: _cleanStr(json['publicKeyJwk']),
        keyFingerprint: _cleanStr(json['keyFingerprint']),
        hasCurrentKeyEnvelope: json['hasCurrentKeyEnvelope'] == true,
      );

  static String? _cleanStr(dynamic value) {
    final text = value?.toString();
    return (text == null || text.isEmpty) ? null : text;
  }
}

class ConversationE2eeKeysDto {
  const ConversationE2eeKeysDto({
    required this.conversationId,
    required this.currentKeyVersion,
    required this.needsKeyRotation,
    required this.myEnvelopes,
    required this.members,
  });

  final String conversationId;
  final int currentKeyVersion;
  final bool needsKeyRotation;
  final List<ConversationKeyEnvelopeDto> myEnvelopes;
  final List<ConversationMemberKeyDto> members;

  factory ConversationE2eeKeysDto.fromJson(Map<String, dynamic> json) =>
      ConversationE2eeKeysDto(
        conversationId: (json['conversationId'] ?? '').toString(),
        currentKeyVersion: (json['currentKeyVersion'] as num?)?.toInt() ?? 0,
        needsKeyRotation: json['needsKeyRotation'] == true,
        myEnvelopes: (json['myEnvelopes'] as List<dynamic>? ?? const [])
            .whereType<Map<dynamic, dynamic>>()
            .map((e) => ConversationKeyEnvelopeDto.fromJson(e.cast<String, dynamic>()))
            .toList(growable: false),
        members: (json['members'] as List<dynamic>? ?? const [])
            .whereType<Map<dynamic, dynamic>>()
            .map((e) => ConversationMemberKeyDto.fromJson(e.cast<String, dynamic>()))
            .toList(growable: false),
      );
}

class DecryptedMessageResult {
  const DecryptedMessageResult({
    required this.text,
    this.attachments = const [],
    this.failed = false,
    this.encrypted = false,
  });

  final String text;
  final List<EncryptedAttachmentMeta> attachments;
  final bool failed;
  final bool encrypted;
}

class _ActiveIdentity {
  const _ActiveIdentity({
    required this.userId,
    required this.publicKeyJwk,
    required this.privateKey,
    required this.fingerprint,
  });

  final String userId;
  final Map<String, dynamic> publicKeyJwk;
  final pc.ECPrivateKey privateKey;
  final String fingerprint;
}

final e2eeControllerProvider =
    NotifierProvider<E2eeController, E2eeState>(E2eeController.new);

/// Điều phối vòng đời khóa E2EE, giải mã tin nhắn, xoay khóa phòng và giải mã tệp `.cenc`.
class E2eeController extends Notifier<E2eeState> {
  static const String _storagePrefix = 'comink.e2ee.key.';

  final FlutterSecureStorage _secureStorage = const FlutterSecureStorage();
  final Dio _downloadDio = Dio();

  _ActiveIdentity? _identity;
  UserE2eeKeyDto? _cachedServerKey;
  Future<void>? _initFuture;

  // conversationId -> keyVersion -> 32-byte raw AES key
  final Map<String, Map<int, Uint8List>> _roomKeysCache = {};
  final Map<String, ConversationE2eeKeysDto> _conversationMetaCache = {};
  final Map<String, Future<ConversationE2eeKeysDto?>> _inFlightMetaLoad = {};
  final Map<String, DecryptedMessageResult> _decryptedTextCache = {};
  final Map<String, EncryptedAttachmentMeta> _attachmentMetaByMediaId = {};
  final Map<String, String> _decryptedFilePathCache = {};
  final Map<String, Future<File>> _inFlightMediaDecrypt = {};

  ApiClient get _api => ref.read(apiClientProvider);

  @override
  E2eeState build() => const E2eeState();

  /// Khởi tạo trạng thái khóa E2EE khi người dùng đăng nhập / khôi phục phiên.
  Future<void> initForUser(String userId) async {
    if (_identity?.userId == userId && state.isReady) {
      return;
    }
    if (_initFuture != null) {
      return _initFuture;
    }

    _initFuture = _runInit(userId).whenComplete(() => _initFuture = null);
    return _initFuture;
  }

  Future<void> _runInit(String userId) async {
    state = E2eeState(status: E2eeStatus.loading, userId: userId, keyRevision: state.keyRevision);

    UserE2eeKeyDto? serverKey;
    try {
      final raw = await _api.get('/api/e2ee/keys/me');
      if (raw is Map) {
        serverKey = UserE2eeKeyDto.fromJson(raw.cast<String, dynamic>());
        _cachedServerKey = serverKey;
      }
    } on ApiException catch (error) {
      if (error.code == 'E2EE_KEY_NOT_FOUND') {
        _cachedServerKey = null;
        _identity = null;
        state = E2eeState(
          status: E2eeStatus.needsSetup,
          userId: userId,
          keyRevision: state.keyRevision,
        );
        return;
      }
      // Lỗi mạng tạm thời: thử đọc khóa cục bộ ở bước tiếp theo.
    }

    final local = await _loadLocalIdentity(userId);
    if (local != null && (serverKey == null || local.fingerprint == serverKey.keyFingerprint)) {
      _identity = local;
      state = E2eeState(
        status: E2eeStatus.ready,
        userId: userId,
        fingerprint: local.fingerprint,
        keyRevision: state.keyRevision + 1,
      );
      return;
    }

    if (serverKey != null) {
      state = E2eeState(
        status: E2eeStatus.needsUnlock,
        userId: userId,
        fingerprint: serverKey.keyFingerprint,
        keyRevision: state.keyRevision,
      );
    } else {
      state = E2eeState(
        status: E2eeStatus.needsSetup,
        userId: userId,
        keyRevision: state.keyRevision,
      );
    }
  }

  /// Tạo cặp khóa P-256 mới và mã hóa khóa riêng tư bằng mã PIN 6 chữ số để sao lưu.
  Future<void> setupWithPin(String userId, String pin) async {
    final pair = await E2eeCrypto.generateIdentityKeyPair();
    final fingerprint = await E2eeCrypto.computeKeyFingerprint(pair.publicKeyJwk);
    final backup = await E2eeCrypto.encryptPrivateKeyWithPin(pair.privateKeyJwk, pin);

    final raw = await _api.put(
      '/api/e2ee/keys',
      data: {
        'publicKeyJwk': E2eeCrypto.serializePublicJwk(pair.publicKeyJwk),
        'encryptedPrivateKey': backup.encryptedPrivateKey,
        'keySalt': backup.keySalt,
        'keyIv': backup.keyIv,
        'kdfIterations': backup.kdfIterations,
        'keyFingerprint': fingerprint,
      },
    );
    if (raw is Map) {
      _cachedServerKey = UserE2eeKeyDto.fromJson(raw.cast<String, dynamic>());
    }

    _identity = _ActiveIdentity(
      userId: userId,
      publicKeyJwk: pair.publicKeyJwk,
      privateKey: pair.privateKey,
      fingerprint: fingerprint,
    );
    await _saveLocalIdentity(
      userId: userId,
      publicKeyJwk: pair.publicKeyJwk,
      privateKeyJwk: pair.privateKeyJwk,
      fingerprint: fingerprint,
    );

    _roomKeysCache.clear();
    _conversationMetaCache.clear();
    _decryptedTextCache.clear();
    state = E2eeState(
      status: E2eeStatus.ready,
      userId: userId,
      fingerprint: fingerprint,
      keyRevision: state.keyRevision + 1,
    );
  }

  /// Mở khóa cặp khóa từ bản sao lưu trên máy chủ bằng mã PIN 6 chữ số.
  Future<void> unlockWithPin(String userId, String pin) async {
    var serverKey = _cachedServerKey;
    if (serverKey == null) {
      final raw = await _api.get('/api/e2ee/keys/me');
      if (raw is! Map) {
        throw const ApiException(code: 'E2EE_KEY_NOT_FOUND');
      }
      serverKey = UserE2eeKeyDto.fromJson(raw.cast<String, dynamic>());
      _cachedServerKey = serverKey;
    }

    final privateKeyJwk = await E2eeCrypto.decryptPrivateKeyWithPin(
      EncryptedPrivateKeyBackup(
        encryptedPrivateKey: serverKey.encryptedPrivateKey,
        keySalt: serverKey.keySalt,
        keyIv: serverKey.keyIv,
        kdfIterations: serverKey.kdfIterations,
      ),
      pin,
    );
    final decodedPub = jsonDecode(serverKey.publicKeyJwk);
    if (decodedPub is! Map) {
      throw const FormatException('Invalid public JWK');
    }
    final publicKeyJwk = decodedPub.cast<String, dynamic>();
    final privateKey = E2eeCrypto.importPrivateKey(privateKeyJwk);

    _identity = _ActiveIdentity(
      userId: userId,
      publicKeyJwk: publicKeyJwk,
      privateKey: privateKey,
      fingerprint: serverKey.keyFingerprint,
    );
    await _saveLocalIdentity(
      userId: userId,
      publicKeyJwk: publicKeyJwk,
      privateKeyJwk: privateKeyJwk,
      fingerprint: serverKey.keyFingerprint,
    );

    _decryptedTextCache.clear();
    state = E2eeState(
      status: E2eeStatus.ready,
      userId: userId,
      fingerprint: serverKey.keyFingerprint,
      keyRevision: state.keyRevision + 1,
    );
  }

  /// Đặt lại cặp khóa và mã PIN mới khi quên PIN cũ.
  Future<void> resetWithNewPin(String userId, String newPin) =>
      setupWithPin(userId, newPin);

  /// Xóa toàn bộ khóa khỏi RAM và Secure Storage khi đăng xuất.
  Future<void> clearSession() async {
    final userId = _identity?.userId ?? state.userId;
    _identity = null;
    _cachedServerKey = null;
    _initFuture = null;
    _roomKeysCache.clear();
    _conversationMetaCache.clear();
    _inFlightMetaLoad.clear();
    _decryptedTextCache.clear();
    _attachmentMetaByMediaId.clear();
    _inFlightMediaDecrypt.clear();
    _decryptedFilePathCache.clear();

    if (userId != null && userId.isNotEmpty) {
      await _secureStorage.delete(key: '$_storagePrefix$userId');
    }
    state = const E2eeState();
  }

  Future<ConversationE2eeKeysDto?> syncConversationKeys(
    String conversationId, {
    bool forceRefresh = false,
  }) async {
    if (_identity == null) return null;
    final meta = await _fetchAndCacheConversationKeys(
      conversationId,
      forceRefresh: forceRefresh,
    );
    if (meta == null) return null;

    for (final env in meta.myEnvelopes) {
      await _unwrapEnvelopeVersion(conversationId, meta, env.keyVersion);
    }
    return meta;
  }

  void handleConversationKeyUpdated(String conversationId) {
    _conversationMetaCache.remove(conversationId);
    state = state.copyWith(keyRevision: state.keyRevision + 1);
  }

  Future<({int keyVersion, Uint8List roomKeyBytes})> ensureConversationRoomKey(
    String conversationId,
  ) async {
    if (_identity == null) {
      throw const ApiException(code: 'E2EE_KEY_NOT_FOUND');
    }

    var meta = await _fetchAndCacheConversationKeys(conversationId, forceRefresh: true);
    if (meta == null) {
      throw const ApiException(code: 'INTERNAL_ERROR');
    }

    if (meta.currentKeyVersion == 0 || meta.needsKeyRotation) {
      return _createAndPublishRoomKey(conversationId, meta.currentKeyVersion + 1, meta);
    }

    var roomKey = await _unwrapEnvelopeVersion(
      conversationId,
      meta,
      meta.currentKeyVersion,
    );
    if (roomKey == null) {
      meta = await _fetchAndCacheConversationKeys(conversationId, forceRefresh: true) ?? meta;
      roomKey = await _unwrapEnvelopeVersion(
        conversationId,
        meta,
        meta.currentKeyVersion,
      );
      if (roomKey == null) {
        return _createAndPublishRoomKey(
          conversationId,
          meta.currentKeyVersion + 1,
          meta,
        );
      }
    }

    await _distributeMissingEnvelopes(conversationId, meta, meta.currentKeyVersion, roomKey);
    return (keyVersion: meta.currentKeyVersion, roomKeyBytes: roomKey);
  }

  /// Mã hóa tin nhắn đi (văn bản + metadata giải mã tệp `.cenc`) thành chuỗi JSON phong bì.
  Future<String> encryptOutgoingMessage(
    String conversationId, {
    String? text,
    List<EncryptedAttachmentMeta> attachments = const [],
  }) async {
    for (final item in attachments) {
      _attachmentMetaByMediaId[item.mediaId] = item;
    }

    try {
      final room = await ensureConversationRoomKey(conversationId);
      return await E2eeCrypto.encryptMessagePayload(
        roomKeyBytes: room.roomKeyBytes,
        keyVersion: room.keyVersion,
        payload: E2eeMessagePlainPayload(text: text, attachments: attachments),
      );
    } on ApiException catch (error) {
      if (error.code == 'E2EE_KEY_VERSION_CONFLICT') {
        _conversationMetaCache.remove(conversationId);
        final room = await ensureConversationRoomKey(conversationId);
        return E2eeCrypto.encryptMessagePayload(
          roomKeyBytes: room.roomKeyBytes,
          keyVersion: room.keyVersion,
          payload: E2eeMessagePlainPayload(text: text, attachments: attachments),
        );
      }
      rethrow;
    }
  }

  /// Lấy nhanh kết quả đã giải mã trong cache để tránh nhấp nháy khi cuộn danh sách.
  DecryptedMessageResult? getCachedDecrypted(String conversationId, String? rawContent) {
    if (rawContent == null || rawContent.isEmpty) return null;
    return _decryptedTextCache['$conversationId::$rawContent'];
  }

  Future<DecryptedMessageResult> decryptMessageContent(
    String conversationId,
    String? rawContent, {
    bool isEncryptedHint = false,
  }) async {
    if (rawContent == null || rawContent.isEmpty) {
      return const DecryptedMessageResult(text: '', encrypted: false);
    }

    final envelope = E2eeCrypto.parseE2eeEnvelope(rawContent);
    if (envelope == null) {
      return DecryptedMessageResult(text: rawContent, encrypted: isEncryptedHint);
    }

    final cacheKey = '$conversationId::$rawContent';
    final cached = _decryptedTextCache[cacheKey];
    if (cached != null) {
      return cached;
    }

    if (_identity == null) {
      return const DecryptedMessageResult(text: '', failed: true, encrypted: true);
    }

    var roomKeyBytes = _roomKeysCache[conversationId]?[envelope.kv];
    if (roomKeyBytes == null) {
      var meta = await _fetchAndCacheConversationKeys(conversationId);
      if (meta != null) {
        roomKeyBytes = await _unwrapEnvelopeVersion(conversationId, meta, envelope.kv);
      }
      if (roomKeyBytes == null) {
        meta = await _fetchAndCacheConversationKeys(conversationId, forceRefresh: true);
        if (meta != null) {
          roomKeyBytes = await _unwrapEnvelopeVersion(conversationId, meta, envelope.kv);
        }
      }
    }

    if (roomKeyBytes == null) {
      return const DecryptedMessageResult(text: '', failed: true, encrypted: true);
    }

    try {
      final plain = await E2eeCrypto.decryptMessagePayload(
        roomKeyBytes: roomKeyBytes,
        envelope: envelope,
      );
      for (final item in plain.attachments) {
        _attachmentMetaByMediaId[item.mediaId] = item;
      }
      final result = DecryptedMessageResult(
        text: plain.text ?? '',
        attachments: plain.attachments,
        failed: false,
        encrypted: true,
      );
      _decryptedTextCache[cacheKey] = result;
      return result;
    } catch (_) {
      return const DecryptedMessageResult(text: '', failed: true, encrypted: true);
    }
  }

  EncryptedAttachmentMeta? getAttachmentMeta(String mediaId) =>
      _attachmentMetaByMediaId[mediaId];

  void seedAttachmentMeta(EncryptedAttachmentMeta meta) {
    _attachmentMetaByMediaId[meta.mediaId] = meta;
  }

  /// Tải tệp `.cenc` đã mã hóa, giải mã cục bộ và lưu tạm để hiển thị ảnh/video/tài liệu.
  Future<File> resolveDecryptedMediaFile({
    required String mediaId,
    required String url,
    required String fallbackFileName,
  }) async {
    final existingPath = _decryptedFilePathCache[mediaId];
    if (existingPath != null) {
      final cachedFile = File(existingPath);
      if (await cachedFile.exists()) {
        return cachedFile;
      }
      _decryptedFilePathCache.remove(mediaId);
    }

    final inFlight = _inFlightMediaDecrypt[mediaId];
    if (inFlight != null) {
      return inFlight;
    }

    final future = _downloadAndDecryptMedia(
      mediaId: mediaId,
      url: url,
      fallbackFileName: fallbackFileName,
    ).whenComplete(() => _inFlightMediaDecrypt.remove(mediaId));

    _inFlightMediaDecrypt[mediaId] = future;
    return future;
  }

  Future<File> _downloadAndDecryptMedia({
    required String mediaId,
    required String url,
    required String fallbackFileName,
  }) async {
    final meta = _attachmentMetaByMediaId[mediaId];
    if (meta == null) {
      throw const ApiException(code: 'E2EE_INVALID_ENVELOPE');
    }

    final resolvedUrl = url.startsWith('http://') || url.startsWith('https://')
        ? url
        : '${AppConfig.apiBaseUrl}${url.startsWith('/') ? '' : '/'}$url';
    final isOwnBackend = resolvedUrl.startsWith(AppConfig.apiBaseUrl);
    final token = _api.accessToken;

    final response = await _downloadDio.get<List<int>>(
      resolvedUrl,
      options: Options(
        responseType: ResponseType.bytes,
        headers: isOwnBackend && token != null && token.isNotEmpty
            ? {'Authorization': 'Bearer $token'}
            : null,
      ),
    );
    final cipherBytes = Uint8List.fromList(response.data ?? const []);
    final plainBytes = await E2eeCrypto.decryptCencBytes(
      cipherBytes: cipherBytes,
      keyBase64: meta.key,
      ivBase64: meta.iv,
    );

    final tempDir = await getTemporaryDirectory();
    final cacheDir = Directory('${tempDir.path}${Platform.pathSeparator}comink_e2ee_media');
    if (!await cacheDir.exists()) {
      await cacheDir.create(recursive: true);
    }
    final rawName = meta.name.isNotEmpty ? meta.name : fallbackFileName;
    final safeName = rawName.replaceAll(RegExp(r'[^a-zA-Z0-9._-]'), '_');
    final outFile = File('${cacheDir.path}${Platform.pathSeparator}${mediaId}_$safeName');
    await outFile.writeAsBytes(plainBytes, flush: true);
    _decryptedFilePathCache[mediaId] = outFile.path;
    return outFile;
  }

  Future<ConversationE2eeKeysDto?> _fetchAndCacheConversationKeys(
    String conversationId, {
    bool forceRefresh = false,
  }) {
    if (!forceRefresh && _conversationMetaCache.containsKey(conversationId)) {
      return Future.value(_conversationMetaCache[conversationId]);
    }
    final existing = _inFlightMetaLoad[conversationId];
    if (!forceRefresh && existing != null) {
      return existing;
    }

    final future = () async {
      try {
        final raw = await _api.get('/api/e2ee/conversations/$conversationId/keys');
        if (raw is! Map) return null;
        final dto = ConversationE2eeKeysDto.fromJson(raw.cast<String, dynamic>());
        _conversationMetaCache[conversationId] = dto;
        return dto;
      } catch (_) {
        return null;
      } finally {
        _inFlightMetaLoad.remove(conversationId);
      }
    }();

    _inFlightMetaLoad[conversationId] = future;
    return future;
  }

  Future<Uint8List?> _unwrapEnvelopeVersion(
    String conversationId,
    ConversationE2eeKeysDto keys,
    int keyVersion,
  ) async {
    final identity = _identity;
    if (identity == null) return null;

    final existing = _roomKeysCache[conversationId]?[keyVersion];
    if (existing != null) return existing;

    ConversationKeyEnvelopeDto? envelope;
    for (final item in keys.myEnvelopes) {
      if (item.keyVersion == keyVersion) {
        envelope = item;
        break;
      }
    }
    if (envelope == null) return null;

    try {
      final senderJwk = (jsonDecode(envelope.senderPublicKeyJwk) as Map).cast<String, dynamic>();
      final roomBytes = await E2eeCrypto.unwrapRoomKey(
        wrappedKeyBase64: envelope.wrappedKey,
        wrapIvBase64: envelope.wrapIv,
        myPrivateKey: identity.privateKey,
        senderPublicKeyJwk: senderJwk,
      );
      _roomKeysCache.putIfAbsent(conversationId, () => {})[keyVersion] = roomBytes;
      return roomBytes;
    } catch (_) {
      return null;
    }
  }

  Future<({int keyVersion, Uint8List roomKeyBytes})> _createAndPublishRoomKey(
    String conversationId,
    int targetVersion,
    ConversationE2eeKeysDto keys,
  ) async {
    final identity = _identity;
    if (identity == null) {
      throw const ApiException(code: 'E2EE_KEY_NOT_FOUND');
    }

    final roomBytes = E2eeCrypto.generateRoomKeyBytes();
    final senderPublicJwk = E2eeCrypto.serializePublicJwk(identity.publicKeyJwk);
    final envelopes = <Map<String, dynamic>>[];

    for (final member in keys.members) {
      final memberJwkStr =
          member.userId == identity.userId ? senderPublicJwk : member.publicKeyJwk;
      if (memberJwkStr == null || memberJwkStr.isEmpty) continue;
      try {
        final memberJwk = (jsonDecode(memberJwkStr) as Map).cast<String, dynamic>();
        final wrapped = await E2eeCrypto.wrapRoomKeyForMember(
          roomKeyBytes: roomBytes,
          myPrivateKey: identity.privateKey,
          memberPublicKeyJwk: memberJwk,
        );
        envelopes.add({
          'userId': member.userId,
          'wrappedKey': wrapped.wrappedKey,
          'wrapIv': wrapped.wrapIv,
        });
      } catch (_) {
        // Bỏ qua JWK không hợp lệ của thành viên.
      }
    }

    if (envelopes.isEmpty) {
      final selfWrapped = await E2eeCrypto.wrapRoomKeyForMember(
        roomKeyBytes: roomBytes,
        myPrivateKey: identity.privateKey,
        memberPublicKeyJwk: identity.publicKeyJwk,
      );
      envelopes.add({
        'userId': identity.userId,
        'wrappedKey': selfWrapped.wrappedKey,
        'wrapIv': selfWrapped.wrapIv,
      });
    }

    final raw = await _api.post(
      '/api/e2ee/conversations/$conversationId/keys',
      data: {
        'keyVersion': targetVersion,
        'senderPublicKeyJwk': senderPublicJwk,
        'envelopes': envelopes,
        'distributeOnly': false,
      },
    );
    if (raw is Map) {
      _conversationMetaCache[conversationId] =
          ConversationE2eeKeysDto.fromJson(raw.cast<String, dynamic>());
    }
    _roomKeysCache.putIfAbsent(conversationId, () => {})[targetVersion] = roomBytes;
    state = state.copyWith(keyRevision: state.keyRevision + 1);
    return (keyVersion: targetVersion, roomKeyBytes: roomBytes);
  }

  Future<void> _distributeMissingEnvelopes(
    String conversationId,
    ConversationE2eeKeysDto keys,
    int keyVersion,
    Uint8List roomBytes,
  ) async {
    final identity = _identity;
    if (identity == null || keyVersion <= 0) return;

    final missing = keys.members
        .where((m) => m.publicKeyJwk != null && m.publicKeyJwk!.isNotEmpty && !m.hasCurrentKeyEnvelope)
        .toList(growable: false);
    if (missing.isEmpty) return;

    final envelopes = <Map<String, dynamic>>[];
    for (final member in missing) {
      try {
        final memberJwk = (jsonDecode(member.publicKeyJwk!) as Map).cast<String, dynamic>();
        final wrapped = await E2eeCrypto.wrapRoomKeyForMember(
          roomKeyBytes: roomBytes,
          myPrivateKey: identity.privateKey,
          memberPublicKeyJwk: memberJwk,
        );
        envelopes.add({
          'userId': member.userId,
          'wrappedKey': wrapped.wrappedKey,
          'wrapIv': wrapped.wrapIv,
        });
      } catch (_) {
        // Bỏ qua JWK không hợp lệ.
      }
    }
    if (envelopes.isEmpty) return;

    try {
      final raw = await _api.post(
        '/api/e2ee/conversations/$conversationId/keys',
        data: {
          'keyVersion': keyVersion,
          'senderPublicKeyJwk': E2eeCrypto.serializePublicJwk(identity.publicKeyJwk),
          'envelopes': envelopes,
          'distributeOnly': true,
        },
      );
      if (raw is Map) {
        _conversationMetaCache[conversationId] =
            ConversationE2eeKeysDto.fromJson(raw.cast<String, dynamic>());
      }
    } catch (_) {
      // Nếu thành viên khác đã phân phối hoặc xoay khóa đồng thời, bỏ qua im lặng.
    }
  }

  Future<_ActiveIdentity?> _loadLocalIdentity(String userId) async {
    final raw = await _secureStorage.read(key: '$_storagePrefix$userId');
    if (raw == null || raw.isEmpty) return null;
    try {
      final map = (jsonDecode(raw) as Map).cast<String, dynamic>();
      final pub = (map['publicKeyJwk'] as Map).cast<String, dynamic>();
      final priv = (map['privateKeyJwk'] as Map).cast<String, dynamic>();
      final fp = (map['fingerprint'] ?? '').toString();
      if (fp.isEmpty) return null;
      return _ActiveIdentity(
        userId: userId,
        publicKeyJwk: pub,
        privateKey: E2eeCrypto.importPrivateKey(priv),
        fingerprint: fp,
      );
    } catch (_) {
      return null;
    }
  }

  Future<void> _saveLocalIdentity({
    required String userId,
    required Map<String, dynamic> publicKeyJwk,
    required Map<String, dynamic> privateKeyJwk,
    required String fingerprint,
  }) {
    return _secureStorage.write(
      key: '$_storagePrefix$userId',
      value: jsonEncode({
        'publicKeyJwk': publicKeyJwk,
        'privateKeyJwk': privateKeyJwk,
        'fingerprint': fingerprint,
      }),
    );
  }
}
