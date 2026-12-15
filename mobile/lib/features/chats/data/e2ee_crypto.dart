import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';

import 'package:cryptography/cryptography.dart';
import 'package:pointycastle/export.dart' as pc;

/// Thư viện mã hóa đầu cuối (E2EE) tương thích hoàn toàn định dạng dây Web Crypto API:
/// - Định danh: ECDH P-256 (`secp256r1`) + HKDF-SHA256 bọc khóa phòng AES-256-GCM.
/// - Sao lưu đa thiết bị: PBKDF2-SHA256 (250.000 vòng) từ mã PIN 6 số → AES-256-GCM.
/// - Tin nhắn & tệp đính kèm `.cenc`: AES-256-GCM với IV ngẫu nhiên 12 byte và thẻ tag 16 byte nối cuối.
class E2eeCrypto {
  E2eeCrypto._();

  static const int defaultKdfIterations = 250000;
  static const int maxEncryptedFileBytes = 50 * 1024 * 1024;
  static final List<int> _hkdfInfo = utf8.encode('Comink-E2EE-RoomKey-v1');
  static final Random _secureRng = Random.secure();

  static final pc.ECDomainParameters _p256Domain = pc.ECCurve_secp256r1();
  static final AesGcm _aesGcm = AesGcm.with256bits();
  static final Hkdf _hkdf = Hkdf(hmac: Hmac.sha256(), outputLength: 32);
  static final Sha256 _sha256 = Sha256();

  static Uint8List randomBytes(int length) {
    final bytes = Uint8List(length);
    for (var i = 0; i < length; i++) {
      bytes[i] = _secureRng.nextInt(256);
    }
    return bytes;
  }

  static pc.FortunaRandom _createFortuna() {
    final rng = pc.FortunaRandom();
    rng.seed(pc.KeyParameter(randomBytes(32)));
    return rng;
  }

  static Uint8List _bigIntToBytes32(BigInt value) {
    final out = Uint8List(32);
    var v = value;
    for (var i = 31; i >= 0; i--) {
      out[i] = (v & BigInt.from(0xff)).toInt();
      v = v >> 8;
    }
    return out;
  }

  static BigInt _bytesToBigInt(Uint8List bytes) {
    var result = BigInt.zero;
    for (final b in bytes) {
      result = (result << 8) | BigInt.from(b);
    }
    return result;
  }

  static String _base64UrlNoPad(List<int> bytes) =>
      base64Url.encode(bytes).replaceAll('=', '');

  static Uint8List _base64UrlDecodeNoPad(String value) {
    final mod = value.length % 4;
    final padded = mod == 0 ? value : value + ('=' * (4 - mod));
    return base64Url.decode(padded);
  }

  /// Sinh cặp khóa định danh ECDH P-256 mới trên thiết bị.
  static Future<E2eeIdentityKeyPair> generateIdentityKeyPair() async {
    final generator = pc.ECKeyGenerator()
      ..init(
        pc.ParametersWithRandom(
          pc.ECKeyGeneratorParameters(_p256Domain),
          _createFortuna(),
        ),
      );
    final pair = generator.generateKeyPair();
    final priv = pair.privateKey;
    final pub = pair.publicKey;
    final q = pub.Q!;

    final x = _base64UrlNoPad(_bigIntToBytes32(q.x!.toBigInteger()!));
    final y = _base64UrlNoPad(_bigIntToBytes32(q.y!.toBigInteger()!));
    final d = _base64UrlNoPad(_bigIntToBytes32(priv.d!));

    final publicKeyJwk = <String, dynamic>{
      'kty': 'EC',
      'crv': 'P-256',
      'x': x,
      'y': y,
    };
    final privateKeyJwk = <String, dynamic>{
      'kty': 'EC',
      'crv': 'P-256',
      'x': x,
      'y': y,
      'd': d,
    };

    return E2eeIdentityKeyPair(
      publicKeyJwk: publicKeyJwk,
      privateKeyJwk: privateKeyJwk,
      privateKey: priv,
    );
  }

  /// Chuẩn hóa JWK công khai để tính vân tay nhất quán với bản Web.
  static String serializePublicJwk(Map<String, dynamic> jwk) => jsonEncode({
        'kty': (jwk['kty'] ?? 'EC').toString(),
        'crv': (jwk['crv'] ?? 'P-256').toString(),
        'x': (jwk['x'] ?? '').toString(),
        'y': (jwk['y'] ?? '').toString(),
      });

  /// Tính vân tay SHA-256 dạng 8 nhóm 4 ký tự hex in hoa.
  static Future<String> computeKeyFingerprint(Map<String, dynamic> publicKeyJwk) async {
    final canonical = serializePublicJwk(publicKeyJwk);
    final digest = await _sha256.hash(utf8.encode(canonical));
    final prefix = digest.bytes.take(16);
    final hex = prefix
        .map((b) => b.toRadixString(16).padLeft(2, '0').toUpperCase())
        .join();
    final groups = <String>[];
    for (var i = 0; i < hex.length; i += 4) {
      groups.add(hex.substring(i, min(i + 4, hex.length)));
    }
    return groups.join(' ');
  }

  static pc.ECPrivateKey importPrivateKey(Map<String, dynamic> jwk) {
    final dBytes = _base64UrlDecodeNoPad((jwk['d'] ?? '').toString());
    return pc.ECPrivateKey(_bytesToBigInt(dBytes), _p256Domain);
  }

  static pc.ECPublicKey importPublicKey(Map<String, dynamic> jwk) {
    final xBytes = _base64UrlDecodeNoPad((jwk['x'] ?? '').toString());
    final yBytes = _base64UrlDecodeNoPad((jwk['y'] ?? '').toString());
    final q = _p256Domain.curve.createPoint(
      _bytesToBigInt(xBytes),
      _bytesToBigInt(yBytes),
    );
    return pc.ECPublicKey(q, _p256Domain);
  }

  static Future<SecretKey> _derivePinWrappingKey(
    String pin,
    Uint8List salt,
    int iterations,
  ) async {
    final pbkdf2 = Pbkdf2(
      macAlgorithm: Hmac.sha256(),
      iterations: iterations,
      bits: 256,
    );
    return pbkdf2.deriveKey(
      secretKey: SecretKey(utf8.encode(pin)),
      nonce: salt,
    );
  }

  static Uint8List _concatSecretBox(SecretBox box) {
    final out = Uint8List(box.cipherText.length + box.mac.bytes.length);
    out.setAll(0, box.cipherText);
    out.setAll(box.cipherText.length, box.mac.bytes);
    return out;
  }

  static SecretBox _splitSecretBox(Uint8List combined, Uint8List iv) {
    if (combined.length < 16) {
      throw const FormatException('Invalid AES-GCM payload length');
    }
    final splitAt = combined.length - 16;
    return SecretBox(
      combined.sublist(0, splitAt),
      nonce: iv,
      mac: Mac(combined.sublist(splitAt)),
    );
  }

  /// Mã hóa khóa riêng tư JWK bằng mã PIN 6 chữ số (PBKDF2 + AES-256-GCM).
  static Future<EncryptedPrivateKeyBackup> encryptPrivateKeyWithPin(
    Map<String, dynamic> privateKeyJwk,
    String pin, {
    int iterations = defaultKdfIterations,
  }) async {
    final salt = randomBytes(16);
    final iv = randomBytes(12);
    final key = await _derivePinWrappingKey(pin, salt, iterations);
    final plainBytes = utf8.encode(jsonEncode(privateKeyJwk));
    final box = await _aesGcm.encrypt(plainBytes, secretKey: key, nonce: iv);

    return EncryptedPrivateKeyBackup(
      encryptedPrivateKey: base64Encode(_concatSecretBox(box)),
      keySalt: base64Encode(salt),
      keyIv: base64Encode(iv),
      kdfIterations: iterations,
    );
  }

  /// Giải mã khóa riêng tư từ bản sao lưu trên máy chủ bằng mã PIN.
  static Future<Map<String, dynamic>> decryptPrivateKeyWithPin(
    EncryptedPrivateKeyBackup backup,
    String pin,
  ) async {
    final salt = base64Decode(backup.keySalt);
    final iv = base64Decode(backup.keyIv);
    final cipher = base64Decode(backup.encryptedPrivateKey);
    final key = await _derivePinWrappingKey(pin, salt, backup.kdfIterations);
    final plain = await _aesGcm.decrypt(
      _splitSecretBox(cipher, iv),
      secretKey: key,
    );
    final decoded = jsonDecode(utf8.decode(plain));
    if (decoded is! Map) {
      throw const FormatException('Invalid JWK JSON');
    }
    return decoded.cast<String, dynamic>();
  }

  /// Sinh khóa đối xứng AES-256-GCM 32 byte ngẫu nhiên cho một phiên bản khóa phòng.
  static Uint8List generateRoomKeyBytes() => randomBytes(32);

  static Future<SecretKey> _derivePairwiseWrapKey({
    required pc.ECPrivateKey myPrivateKey,
    required pc.ECPublicKey peerPublicKey,
    required Uint8List saltIv,
  }) async {
    final agreement = pc.ECDHBasicAgreement()..init(myPrivateKey);
    final sharedBigInt = agreement.calculateAgreement(peerPublicKey);
    final sharedBytes = _bigIntToBytes32(sharedBigInt);
    return _hkdf.deriveKey(
      secretKey: SecretKey(sharedBytes),
      nonce: saltIv,
      info: _hkdfInfo,
    );
  }

  /// Bọc khóa phòng AES-256 riêng cho một thành viên bằng ECDH P-256 + HKDF-SHA256.
  static Future<WrappedRoomKey> wrapRoomKeyForMember({
    required Uint8List roomKeyBytes,
    required pc.ECPrivateKey myPrivateKey,
    required Map<String, dynamic> memberPublicKeyJwk,
  }) async {
    final peerPublicKey = importPublicKey(memberPublicKeyJwk);
    final iv = randomBytes(12);
    final wrapKey = await _derivePairwiseWrapKey(
      myPrivateKey: myPrivateKey,
      peerPublicKey: peerPublicKey,
      saltIv: iv,
    );
    final box = await _aesGcm.encrypt(roomKeyBytes, secretKey: wrapKey, nonce: iv);
    return WrappedRoomKey(
      wrappedKey: base64Encode(_concatSecretBox(box)),
      wrapIv: base64Encode(iv),
    );
  }

  /// Mở phong bì khóa phòng từ thành viên phân phối bằng khóa riêng tư của mình.
  static Future<Uint8List> unwrapRoomKey({
    required String wrappedKeyBase64,
    required String wrapIvBase64,
    required pc.ECPrivateKey myPrivateKey,
    required Map<String, dynamic> senderPublicKeyJwk,
  }) async {
    final senderPublicKey = importPublicKey(senderPublicKeyJwk);
    final iv = base64Decode(wrapIvBase64);
    final cipher = base64Decode(wrappedKeyBase64);
    final wrapKey = await _derivePairwiseWrapKey(
      myPrivateKey: myPrivateKey,
      peerPublicKey: senderPublicKey,
      saltIv: iv,
    );
    final plain = await _aesGcm.decrypt(
      _splitSecretBox(cipher, iv),
      secretKey: wrapKey,
    );
    return Uint8List.fromList(plain);
  }

  /// Mã hóa tin nhắn (văn bản + metadata giải mã tệp đính kèm) thành chuỗi JSON phong bì E2EE.
  static Future<String> encryptMessagePayload({
    required Uint8List roomKeyBytes,
    required int keyVersion,
    required E2eeMessagePlainPayload payload,
  }) async {
    final iv = randomBytes(12);
    final plainBytes = utf8.encode(jsonEncode(payload.toJson()));
    final box = await _aesGcm.encrypt(
      plainBytes,
      secretKey: SecretKey(roomKeyBytes),
      nonce: iv,
    );
    return jsonEncode({
      'v': 1,
      'kv': keyVersion,
      'iv': base64Encode(iv),
      'ct': base64Encode(_concatSecretBox(box)),
    });
  }

  /// Phân tích chuỗi JSON phong bì mã hóa đầu cuối; trả null nếu không phải E2EE.
  static E2eeCipherEnvelope? parseE2eeEnvelope(String? content) {
    if (content == null) return null;
    final trimmed = content.trim();
    if (!trimmed.startsWith('{')) return null;
    try {
      final decoded = jsonDecode(trimmed);
      if (decoded is! Map) return null;
      final v = decoded['v'];
      final kv = decoded['kv'];
      final iv = decoded['iv'];
      final ct = decoded['ct'];
      if (v == 1 && kv is num && iv is String && ct is String) {
        return E2eeCipherEnvelope(
          v: 1,
          kv: kv.toInt(),
          iv: iv,
          ct: ct,
        );
      }
    } catch (_) {
      // Không phải JSON E2EE hợp lệ.
    }
    return null;
  }

  /// Giải mã phong bì tin nhắn E2EE bằng khóa phòng tương ứng.
  static Future<E2eeMessagePlainPayload> decryptMessagePayload({
    required Uint8List roomKeyBytes,
    required E2eeCipherEnvelope envelope,
  }) async {
    final iv = base64Decode(envelope.iv);
    final cipher = base64Decode(envelope.ct);
    final plain = await _aesGcm.decrypt(
      _splitSecretBox(cipher, iv),
      secretKey: SecretKey(roomKeyBytes),
    );
    final decoded = jsonDecode(utf8.decode(plain));
    if (decoded is! Map) {
      throw const FormatException('Invalid decrypted payload');
    }
    return E2eeMessagePlainPayload.fromJson(decoded.cast<String, dynamic>());
  }

  /// Mã hóa dữ liệu tệp thô thành mảng byte `.cenc` (ciphertext || GCM tag) trước khi tải lên.
  static Future<EncryptedCencPayload> encryptBytesToCenc(Uint8List plainBytes) async {
    final rawKey = randomBytes(32);
    final iv = randomBytes(12);
    final box = await _aesGcm.encrypt(
      plainBytes,
      secretKey: SecretKey(rawKey),
      nonce: iv,
    );
    return EncryptedCencPayload(
      encryptedBytes: _concatSecretBox(box),
      keyBase64: base64Encode(rawKey),
      ivBase64: base64Encode(iv),
    );
  }

  /// Giải mã dữ liệu nhị phân `.cenc` tải về bằng `keyBase64` và `ivBase64`.
  static Future<Uint8List> decryptCencBytes({
    required Uint8List cipherBytes,
    required String keyBase64,
    required String ivBase64,
  }) async {
    final rawKey = base64Decode(keyBase64);
    final iv = base64Decode(ivBase64);
    final plain = await _aesGcm.decrypt(
      _splitSecretBox(cipherBytes, iv),
      secretKey: SecretKey(rawKey),
    );
    return Uint8List.fromList(plain);
  }
}

class E2eeIdentityKeyPair {
  const E2eeIdentityKeyPair({
    required this.publicKeyJwk,
    required this.privateKeyJwk,
    required this.privateKey,
  });

  final Map<String, dynamic> publicKeyJwk;
  final Map<String, dynamic> privateKeyJwk;
  final pc.ECPrivateKey privateKey;
}

class EncryptedPrivateKeyBackup {
  const EncryptedPrivateKeyBackup({
    required this.encryptedPrivateKey,
    required this.keySalt,
    required this.keyIv,
    required this.kdfIterations,
  });

  final String encryptedPrivateKey;
  final String keySalt;
  final String keyIv;
  final int kdfIterations;
}

class WrappedRoomKey {
  const WrappedRoomKey({required this.wrappedKey, required this.wrapIv});

  final String wrappedKey;
  final String wrapIv;
}

class EncryptedAttachmentMeta {
  const EncryptedAttachmentMeta({
    required this.mediaId,
    required this.key,
    required this.iv,
    required this.mimeType,
    required this.name,
    required this.size,
    required this.resourceType,
  });

  final String mediaId;
  final String key;
  final String iv;
  final String mimeType;
  final String name;
  final int size;
  final String resourceType; // 'Image' | 'Video' | 'File'

  Map<String, dynamic> toJson() => {
        'mediaId': mediaId,
        'key': key,
        'iv': iv,
        'mimeType': mimeType,
        'name': name,
        'size': size,
        'resourceType': resourceType,
      };

  factory EncryptedAttachmentMeta.fromJson(Map<String, dynamic> json) =>
      EncryptedAttachmentMeta(
        mediaId: (json['mediaId'] ?? '').toString(),
        key: (json['key'] ?? '').toString(),
        iv: (json['iv'] ?? '').toString(),
        mimeType: (json['mimeType'] ?? 'application/octet-stream').toString(),
        name: (json['name'] ?? 'file').toString(),
        size: (json['size'] as num?)?.toInt() ?? 0,
        resourceType: (json['resourceType'] ?? 'File').toString(),
      );
}

class E2eeMessagePlainPayload {
  const E2eeMessagePlainPayload({
    this.text,
    this.attachments = const [],
  });

  final String? text;
  final List<EncryptedAttachmentMeta> attachments;

  Map<String, dynamic> toJson() => {
        'text': text,
        if (attachments.isNotEmpty)
          'attachments': attachments.map((a) => a.toJson()).toList(growable: false),
      };

  factory E2eeMessagePlainPayload.fromJson(Map<String, dynamic> json) =>
      E2eeMessagePlainPayload(
        text: json['text']?.toString(),
        attachments: (json['attachments'] as List<dynamic>? ?? const [])
            .whereType<Map<dynamic, dynamic>>()
            .map((a) => EncryptedAttachmentMeta.fromJson(a.cast<String, dynamic>()))
            .toList(growable: false),
      );
}

class E2eeCipherEnvelope {
  const E2eeCipherEnvelope({
    required this.v,
    required this.kv,
    required this.iv,
    required this.ct,
  });

  final int v;
  final int kv;
  final String iv;
  final String ct;
}

class EncryptedCencPayload {
  const EncryptedCencPayload({
    required this.encryptedBytes,
    required this.keyBase64,
    required this.ivBase64,
  });

  final Uint8List encryptedBytes;
  final String keyBase64;
  final String ivBase64;
}
