/**
 * Thư viện mã hóa đầu cuối (E2EE) thuần Web Crypto API:
 * - Định danh: ECDH P-256 + HKDF-SHA256 bọc khóa phòng AES-256-GCM.
 * - Sao lưu đa thiết bị: PBKDF2-SHA256 (250.000 vòng) từ mã PIN 6 số → AES-256-GCM.
 * - Tin nhắn & tệp đính kèm: AES-256-GCM với IV ngẫu nhiên 12 bytes.
 */

export const DEFAULT_KDF_ITERATIONS = 250_000
const HKDF_INFO = new TextEncoder().encode('Comink-E2EE-RoomKey-v1')

export interface E2eeKeyPairJwk {
  publicKeyJwk: JsonWebKey
  privateKeyJwk: JsonWebKey
}

export interface EncryptedPrivateKeyBackup {
  encryptedPrivateKey: string
  keySalt: string
  keyIv: string
  kdfIterations: number
}

export interface EncryptedAttachmentMeta {
  mediaId: string
  key: string
  iv: string
  mimeType: string
  name: string
  size: number
  resourceType: 'Image' | 'Video' | 'File'
}

export interface E2eeMessagePlainPayload {
  text?: string | null
  attachments?: EncryptedAttachmentMeta[]
}

export interface E2eeCipherEnvelope {
  v: number
  kv: number
  iv: string
  ct: string
}

function bytesToBase64(bytes: Uint8Array): string {
  const chunkSize = 0x8000
  const chunks: string[] = []
  for (let i = 0; i < bytes.length; i += chunkSize) {
    const slice = bytes.subarray(i, Math.min(i + chunkSize, bytes.length))
    chunks.push(String.fromCharCode(...slice))
  }
  return btoa(chunks.join(''))
}

function base64ToBytes(base64: string): Uint8Array<ArrayBuffer> {
  const binary = atob(base64)
  const buffer = new ArrayBuffer(binary.length)
  const bytes = new Uint8Array(buffer)
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i)
  }
  return bytes
}

function randomBytes(length: number): Uint8Array<ArrayBuffer> {
  const buffer = new ArrayBuffer(length)
  const arr = new Uint8Array(buffer)
  crypto.getRandomValues(arr)
  return arr
}

/** Sinh cặp khóa định danh ECDH P-256 mới trên thiết bị. */
export async function generateIdentityKeyPair(): Promise<E2eeKeyPairJwk> {
  const pair = await crypto.subtle.generateKey(
    { name: 'ECDH', namedCurve: 'P-256' },
    true,
    ['deriveKey', 'deriveBits'],
  )
  const [publicKeyJwk, privateKeyJwk] = await Promise.all([
    crypto.subtle.exportKey('jwk', pair.publicKey),
    crypto.subtle.exportKey('jwk', pair.privateKey),
  ])
  return { publicKeyJwk, privateKeyJwk }
}

/** Chuẩn hóa JWK công khai để tính fingerprint nhất quán giữa các thiết bị. */
export function serializePublicJwk(jwk: JsonWebKey): string {
  return JSON.stringify({
    kty: jwk.kty,
    crv: jwk.crv,
    x: jwk.x,
    y: jwk.y,
  })
}

/** Tính vân tay SHA-256 dạng 8 nhóm 4 ký tự hex (dễ đọc khi xác minh trực tiếp). */
export async function computeKeyFingerprint(publicKeyJwk: JsonWebKey): Promise<string> {
  const canonical = serializePublicJwk(publicKeyJwk)
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(canonical))
  const hex = Array.from(new Uint8Array(digest))
    .slice(0, 16)
    .map((b) => b.toString(16).padStart(2, '0').toUpperCase())
    .join('')
  return hex.match(/.{1,4}/g)?.join(' ') ?? hex
}

async function derivePinWrappingKey(
  pin: string,
  salt: Uint8Array<ArrayBuffer>,
  iterations: number,
): Promise<CryptoKey> {
  const baseKey = await crypto.subtle.importKey(
    'raw',
    new TextEncoder().encode(pin),
    'PBKDF2',
    false,
    ['deriveKey'],
  )

  return crypto.subtle.deriveKey(
    {
      name: 'PBKDF2',
      salt,
      iterations,
      hash: 'SHA-256',
    },
    baseKey,
    { name: 'AES-GCM', length: 256 },
    false,
    ['encrypt', 'decrypt'],
  )
}

/** Mã hóa khóa riêng tư JWK bằng mã PIN 6 số (PBKDF2 + AES-256-GCM) trước khi sao lưu lên server. */
export async function encryptPrivateKeyWithPin(
  privateKeyJwk: JsonWebKey,
  pin: string,
  iterations = DEFAULT_KDF_ITERATIONS,
): Promise<EncryptedPrivateKeyBackup> {
  const salt = randomBytes(16)
  const iv = randomBytes(12)
  const key = await derivePinWrappingKey(pin, salt, iterations)
  const plainBytes = new TextEncoder().encode(JSON.stringify(privateKeyJwk))
  const cipherBuffer = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, plainBytes)

  return {
    encryptedPrivateKey: bytesToBase64(new Uint8Array(cipherBuffer)),
    keySalt: bytesToBase64(salt),
    keyIv: bytesToBase64(iv),
    kdfIterations: iterations,
  }
}

/** Giải mã khóa riêng tư từ bản sao lưu trên server bằng mã PIN người dùng nhập. */
export async function decryptPrivateKeyWithPin(
  backup: EncryptedPrivateKeyBackup,
  pin: string,
): Promise<JsonWebKey> {
  const salt = base64ToBytes(backup.keySalt)
  const iv = base64ToBytes(backup.keyIv)
  const cipher = base64ToBytes(backup.encryptedPrivateKey)
  const key = await derivePinWrappingKey(pin, salt, backup.kdfIterations)
  const plainBuffer = await crypto.subtle.decrypt({ name: 'AES-GCM', iv }, key, cipher)
  return JSON.parse(new TextDecoder().decode(plainBuffer)) as JsonWebKey
}

/** Nạp Private Key ECDH P-256 từ JWK. */
export async function importPrivateKey(jwk: JsonWebKey): Promise<CryptoKey> {
  return crypto.subtle.importKey('jwk', jwk, { name: 'ECDH', namedCurve: 'P-256' }, false, [
    'deriveKey',
    'deriveBits',
  ])
}

/** Nạp Public Key ECDH P-256 từ JWK. */
export async function importPublicKey(jwk: JsonWebKey): Promise<CryptoKey> {
  return crypto.subtle.importKey('jwk', jwk, { name: 'ECDH', namedCurve: 'P-256' }, false, [])
}

/** Sinh khóa đối xứng AES-256-GCM mới cho một phiên bản khóa của hội thoại. */
export async function generateRoomKey(): Promise<Uint8Array<ArrayBuffer>> {
  return randomBytes(32)
}

export async function importRoomAesKey(rawKeyBytes: Uint8Array<ArrayBuffer>): Promise<CryptoKey> {
  return crypto.subtle.importKey('raw', rawKeyBytes, { name: 'AES-GCM', length: 256 }, false, [
    'encrypt',
    'decrypt',
  ])
}

async function derivePairwiseWrapKey(
  myPrivateKey: CryptoKey,
  peerPublicKey: CryptoKey,
  saltContext: Uint8Array<ArrayBuffer>,
): Promise<CryptoKey> {
  const sharedBits = await crypto.subtle.deriveBits(
    { name: 'ECDH', public: peerPublicKey },
    myPrivateKey,
    256,
  )
  const hkdfKey = await crypto.subtle.importKey('raw', sharedBits, 'HKDF', false, ['deriveKey'])
  return crypto.subtle.deriveKey(
    {
      name: 'HKDF',
      hash: 'SHA-256',
      salt: saltContext,
      info: HKDF_INFO,
    },
    hkdfKey,
    { name: 'AES-GCM', length: 256 },
    false,
    ['encrypt', 'decrypt'],
  )
}

/** Bọc khóa phòng AES-256 riêng cho một thành viên bằng ECDH P-256 + HKDF-SHA256. */
export async function wrapRoomKeyForMember(
  roomKeyBytes: Uint8Array<ArrayBuffer>,
  myPrivateKey: CryptoKey,
  memberPublicKeyJwk: JsonWebKey,
): Promise<{ wrappedKey: string; wrapIv: string }> {
  const memberPublicKey = await importPublicKey(memberPublicKeyJwk)
  const iv = randomBytes(12)
  const wrapKey = await derivePairwiseWrapKey(myPrivateKey, memberPublicKey, iv)
  const wrapped = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, wrapKey, roomKeyBytes)
  return {
    wrappedKey: bytesToBase64(new Uint8Array(wrapped)),
    wrapIv: bytesToBase64(iv),
  }
}

/** Mở phong bì khóa phòng từ thành viên đã phân phối bằng khóa riêng tư của chính mình. */
export async function unwrapRoomKey(
  wrappedKeyBase64: string,
  wrapIvBase64: string,
  myPrivateKey: CryptoKey,
  senderPublicKeyJwk: JsonWebKey,
): Promise<Uint8Array<ArrayBuffer>> {
  const senderPublicKey = await importPublicKey(senderPublicKeyJwk)
  const iv = base64ToBytes(wrapIvBase64)
  const cipher = base64ToBytes(wrappedKeyBase64)
  const wrapKey = await derivePairwiseWrapKey(myPrivateKey, senderPublicKey, iv)
  const plainBuffer = await crypto.subtle.decrypt({ name: 'AES-GCM', iv }, wrapKey, cipher)
  return new Uint8Array(plainBuffer)
}

/** Mã hóa tin nhắn (văn bản + metadata giải mã tệp đính kèm) thành chuỗi JSON phong bì E2EE. */
export async function encryptMessagePayload(
  roomAesKey: CryptoKey,
  keyVersion: number,
  payload: E2eeMessagePlainPayload,
): Promise<string> {
  const iv = randomBytes(12)
  const plain = new TextEncoder().encode(JSON.stringify(payload))
  const cipher = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, roomAesKey, plain)
  const envelope: E2eeCipherEnvelope = {
    v: 1,
    kv: keyVersion,
    iv: bytesToBase64(iv),
    ct: bytesToBase64(new Uint8Array(cipher)),
  }
  return JSON.stringify(envelope)
}

/** Phân tích chuỗi JSON phong bì mã hóa đầu cuối; trả `null` nếu không đúng cấu trúc. */
export function parseE2eeEnvelope(content: string | null | undefined): E2eeCipherEnvelope | null {
  if (!content) return null
  const trimmed = content.trim()
  if (!trimmed.startsWith('{')) return null
  try {
    const parsed = JSON.parse(trimmed) as Partial<E2eeCipherEnvelope>
    if (
      parsed.v === 1 &&
      typeof parsed.kv === 'number' &&
      typeof parsed.iv === 'string' &&
      typeof parsed.ct === 'string'
    ) {
      return parsed as E2eeCipherEnvelope
    }
  } catch {
    // Không phải JSON E2EE hợp lệ.
  }
  return null
}

/** Giải mã nội dung phong bì E2EE bằng khóa phòng tương ứng. */
export async function decryptMessagePayload(
  roomAesKey: CryptoKey,
  envelope: E2eeCipherEnvelope,
): Promise<E2eeMessagePlainPayload> {
  const iv = base64ToBytes(envelope.iv)
  const ct = base64ToBytes(envelope.ct)
  const plain = await crypto.subtle.decrypt({ name: 'AES-GCM', iv }, roomAesKey, ct)
  return JSON.parse(new TextDecoder().decode(plain)) as E2eeMessagePlainPayload
}

/** Mã hóa tệp Ảnh / Video / Tài liệu thành Blob nhị phân `encrypted.cenc` trước khi tải lên Cloudinary/Local. */
export async function encryptFileToCenc(file: File): Promise<{
  encryptedFile: File
  keyBase64: string
  ivBase64: string
}> {
  const rawKey = randomBytes(32)
  const aesKey = await importRoomAesKey(rawKey)
  const iv = randomBytes(12)
  const plainBuffer = await file.arrayBuffer()
  const cipherBuffer = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, aesKey, plainBuffer)
  const encryptedFile = new File([cipherBuffer], 'encrypted.cenc', {
    type: 'application/x-comink-encrypted',
  })

  return {
    encryptedFile,
    keyBase64: bytesToBase64(rawKey),
    ivBase64: bytesToBase64(iv),
  }
}

/** Giải mã dữ liệu `.cenc` tải về thành Blob gốc đúng MIME type để xem/tải xuống tại client. */
export async function decryptCencToBlob(
  cipherBuffer: ArrayBuffer,
  keyBase64: string,
  ivBase64: string,
  mimeType: string,
): Promise<Blob> {
  const rawKey = base64ToBytes(keyBase64)
  const aesKey = await importRoomAesKey(rawKey)
  const iv = base64ToBytes(ivBase64)
  const plainBuffer = await crypto.subtle.decrypt({ name: 'AES-GCM', iv }, aesKey, cipherBuffer)
  return new Blob([plainBuffer], { type: mimeType || 'application/octet-stream' })
}
