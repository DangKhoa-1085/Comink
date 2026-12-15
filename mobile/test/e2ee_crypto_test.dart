import 'dart:convert';
import 'dart:typed_data';

import 'package:comink_mobile/features/chats/data/e2ee_crypto.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('E2eeCrypto', () {
    test('generates P-256 identity JWK and deterministic 8-group SHA-256 fingerprint', () async {
      final pair = await E2eeCrypto.generateIdentityKeyPair();
      expect(pair.publicKeyJwk['kty'], 'EC');
      expect(pair.publicKeyJwk['crv'], 'P-256');
      expect(pair.publicKeyJwk['x'], isA<String>());
      expect(pair.publicKeyJwk['y'], isA<String>());
      expect(pair.privateKeyJwk['d'], isA<String>());

      final fp1 = await E2eeCrypto.computeKeyFingerprint(pair.publicKeyJwk);
      final fp2 = await E2eeCrypto.computeKeyFingerprint(pair.publicKeyJwk);
      expect(fp1, fp2);
      expect(RegExp(r'^[0-9A-F]{4}( [0-9A-F]{4}){7}$').hasMatch(fp1), isTrue);

      final canonical = jsonDecode(E2eeCrypto.serializePublicJwk(pair.publicKeyJwk))
          as Map<String, dynamic>;
      expect(canonical.keys.toList(), ['kty', 'crv', 'x', 'y']);
    });

    test('encrypts and decrypts private key backup with 6-digit PIN', () async {
      expect(E2eeCrypto.defaultKdfIterations, 250000);
      final pair = await E2eeCrypto.generateIdentityKeyPair();

      final backup = await E2eeCrypto.encryptPrivateKeyWithPin(
        pair.privateKeyJwk,
        '123456',
        iterations: 1000,
      );
      final restored = await E2eeCrypto.decryptPrivateKeyWithPin(backup, '123456');
      expect(restored['d'], pair.privateKeyJwk['d']);
      expect(restored['x'], pair.privateKeyJwk['x']);
      expect(restored['y'], pair.privateKeyJwk['y']);

      await expectLater(
        () => E2eeCrypto.decryptPrivateKeyWithPin(backup, '000000'),
        throwsA(anything),
      );
    });

    test('wraps and unwraps room key between two P-256 users via ECDH + HKDF-SHA256', () async {
      final alice = await E2eeCrypto.generateIdentityKeyPair();
      final bob = await E2eeCrypto.generateIdentityKeyPair();
      final roomKey = E2eeCrypto.generateRoomKeyBytes();

      final wrappedForBob = await E2eeCrypto.wrapRoomKeyForMember(
        roomKeyBytes: roomKey,
        myPrivateKey: alice.privateKey,
        memberPublicKeyJwk: bob.publicKeyJwk,
      );

      final unwrappedByBob = await E2eeCrypto.unwrapRoomKey(
        wrappedKeyBase64: wrappedForBob.wrappedKey,
        wrapIvBase64: wrappedForBob.wrapIv,
        myPrivateKey: bob.privateKey,
        senderPublicKeyJwk: alice.publicKeyJwk,
      );

      expect(unwrappedByBob, roomKey);
    });

    test('encrypts, parses, and decrypts message envelope with text and attachments metadata', () async {
      final roomKey = E2eeCrypto.generateRoomKeyBytes();
      const attachment = EncryptedAttachmentMeta(
        mediaId: 'm-123',
        key: 'ZmFrZWtleQ==',
        iv: 'ZmFrZWl2',
        mimeType: 'application/pdf',
        name: 'slides.pdf',
        size: 4096,
        resourceType: 'File',
      );

      final cipherJson = await E2eeCrypto.encryptMessagePayload(
        roomKeyBytes: roomKey,
        keyVersion: 3,
        payload: const E2eeMessagePlainPayload(
          text: 'Xin chào Comink E2EE 🔒',
          attachments: [attachment],
        ),
      );

      final envelope = E2eeCrypto.parseE2eeEnvelope(cipherJson);
      expect(envelope, isNotNull);
      expect(envelope!.v, 1);
      expect(envelope.kv, 3);

      final decrypted = await E2eeCrypto.decryptMessagePayload(
        roomKeyBytes: roomKey,
        envelope: envelope,
      );
      expect(decrypted.text, 'Xin chào Comink E2EE 🔒');
      expect(decrypted.attachments.length, 1);
      expect(decrypted.attachments.first.mediaId, 'm-123');
      expect(decrypted.attachments.first.name, 'slides.pdf');
      expect(decrypted.attachments.first.resourceType, 'File');
    });

    test('encrypts and decrypts binary .cenc payload roundtrip', () async {
      final original = Uint8List.fromList(utf8.encode('Comink confidential attachment payload 123456'));
      final cenc = await E2eeCrypto.encryptBytesToCenc(original);
      expect(cenc.encryptedBytes, isNot(original));
      expect(cenc.encryptedBytes.length, original.length + 16);

      final restored = await E2eeCrypto.decryptCencBytes(
        cipherBytes: cenc.encryptedBytes,
        keyBase64: cenc.keyBase64,
        ivBase64: cenc.ivBase64,
      );
      expect(restored, original);
    });
  });
}
