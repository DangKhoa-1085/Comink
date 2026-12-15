/**
 * Điều phối vòng đời khóa E2EE, giải mã tin nhắn, xoay khóa nhóm và giải mã tệp đính kèm.
 */
import { e2eeApi, type ConversationE2eeKeys, type UserE2eeKey } from '../api/e2ee'
import { ApiError } from './http'
import {
  computeKeyFingerprint,
  decryptCencToBlob,
  decryptMessagePayload,
  decryptPrivateKeyWithPin,
  encryptMessagePayload,
  encryptPrivateKeyWithPin,
  generateIdentityKeyPair,
  generateRoomKey,
  importPrivateKey,
  importRoomAesKey,
  parseE2eeEnvelope,
  serializePublicJwk,
  unwrapRoomKey,
  wrapRoomKeyForMember,
  type E2eeMessagePlainPayload,
  type EncryptedAttachmentMeta,
} from './e2eeCrypto'
import {
  clearAllLocalE2eeKeys,
  loadLocalE2eeKey,
  saveLocalE2eeKey,
} from './e2eeStorage'
import { useE2eeStore } from '../stores/e2eeStore'

interface ActiveIdentity {
  userId: string
  publicKeyJwk: JsonWebKey
  privateKey: CryptoKey
  fingerprint: string
}

interface CachedRoomKey {
  rawBytes: Uint8Array<ArrayBuffer>
  aesKey: CryptoKey
}

export interface DecryptedMessageResult {
  text: string
  attachments: EncryptedAttachmentMeta[]
  failed: boolean
  encrypted: boolean
}

let activeIdentity: ActiveIdentity | null = null
let cachedServerKey: UserE2eeKey | null = null
let initPromise: Promise<void> | null = null

const roomKeysCache = new Map<string, Map<number, CachedRoomKey>>()
const conversationMetaCache = new Map<string, ConversationE2eeKeys>()
const inFlightMetaLoad = new Map<string, Promise<ConversationE2eeKeys | null>>()
const decryptedMediaUrlCache = new Map<string, string>()
const inFlightMediaDecrypt = new Map<string, Promise<string>>()
const attachmentMetaByMediaId = new Map<string, EncryptedAttachmentMeta>()

function storeRoomKey(
  conversationId: string,
  keyVersion: number,
  rawBytes: Uint8Array<ArrayBuffer>,
  aesKey: CryptoKey,
) {
  let versionMap = roomKeysCache.get(conversationId)
  if (!versionMap) {
    versionMap = new Map()
    roomKeysCache.set(conversationId, versionMap)
  }
  versionMap.set(keyVersion, { rawBytes, aesKey })
}

async function fetchAndCacheConversationKeys(
  conversationId: string,
  forceRefresh = false,
): Promise<ConversationE2eeKeys | null> {
  if (!forceRefresh && conversationMetaCache.has(conversationId)) {
    return conversationMetaCache.get(conversationId)!
  }

  const existing = inFlightMetaLoad.get(conversationId)
  if (!forceRefresh && existing) {
    return existing
  }

  const promise = (async () => {
    try {
      const data = await e2eeApi.getConversationKeys(conversationId)
      conversationMetaCache.set(conversationId, data)
      return data
    } catch {
      return null
    } finally {
      inFlightMetaLoad.delete(conversationId)
    }
  })()

  inFlightMetaLoad.set(conversationId, promise)
  return promise
}

async function unwrapEnvelopeVersion(
  conversationId: string,
  keys: ConversationE2eeKeys,
  keyVersion: number,
): Promise<CachedRoomKey | null> {
  if (!activeIdentity) return null

  const existing = roomKeysCache.get(conversationId)?.get(keyVersion)
  if (existing) return existing

  const envelope = keys.myEnvelopes.find((e) => e.keyVersion === keyVersion)
  if (!envelope) return null

  try {
    const senderJwk = JSON.parse(envelope.senderPublicKeyJwk) as JsonWebKey
    const rawBytes = await unwrapRoomKey(
      envelope.wrappedKey,
      envelope.wrapIv,
      activeIdentity.privateKey,
      senderJwk,
    )
    const aesKey = await importRoomAesKey(rawBytes)
    storeRoomKey(conversationId, keyVersion, rawBytes, aesKey)
    return { rawBytes, aesKey }
  } catch {
    return null
  }
}

async function createAndPublishRoomKey(
  conversationId: string,
  targetVersion: number,
  keys: ConversationE2eeKeys,
): Promise<{ keyVersion: number; aesKey: CryptoKey }> {
  if (!activeIdentity) {
    throw new Error('E2EE identity is not unlocked.')
  }

  const rawBytes = await generateRoomKey()
  const aesKey = await importRoomAesKey(rawBytes)
  const senderPublicJwk = serializePublicJwk(activeIdentity.publicKeyJwk)

  const envelopes: { userId: string; wrappedKey: string; wrapIv: string }[] = []
  for (const member of keys.members) {
    const memberJwkString =
      member.userId === activeIdentity.userId ? senderPublicJwk : member.publicKeyJwk
    if (!memberJwkString) continue
    try {
      const memberJwk = JSON.parse(memberJwkString) as JsonWebKey
      const wrapped = await wrapRoomKeyForMember(rawBytes, activeIdentity.privateKey, memberJwk)
      envelopes.push({
        userId: member.userId,
        wrappedKey: wrapped.wrappedKey,
        wrapIv: wrapped.wrapIv,
      })
    } catch {
      // Bỏ qua thành viên có khóa JWK lỗi.
    }
  }

  if (envelopes.length === 0) {
    const selfWrapped = await wrapRoomKeyForMember(
      rawBytes,
      activeIdentity.privateKey,
      activeIdentity.publicKeyJwk,
    )
    envelopes.push({
      userId: activeIdentity.userId,
      wrappedKey: selfWrapped.wrappedKey,
      wrapIv: selfWrapped.wrapIv,
    })
  }

  const updated = await e2eeApi.publishConversationKeys(conversationId, {
    keyVersion: targetVersion,
    senderPublicKeyJwk: senderPublicJwk,
    envelopes,
    distributeOnly: false,
  })

  conversationMetaCache.set(conversationId, updated)
  storeRoomKey(conversationId, targetVersion, rawBytes, aesKey)
  useE2eeStore.getState().bumpKeyRevision()
  return { keyVersion: targetVersion, aesKey }
}

async function distributeMissingEnvelopes(
  conversationId: string,
  keys: ConversationE2eeKeys,
  roomKey: CachedRoomKey,
): Promise<void> {
  if (!activeIdentity || keys.currentKeyVersion <= 0) return

  const missingMembers = keys.members.filter(
    (m) => m.publicKeyJwk && !m.hasCurrentKeyEnvelope,
  )
  if (missingMembers.length === 0) return

  const senderPublicJwk = serializePublicJwk(activeIdentity.publicKeyJwk)
  const envelopes: { userId: string; wrappedKey: string; wrapIv: string }[] = []
  for (const member of missingMembers) {
    if (!member.publicKeyJwk) continue
    try {
      const memberJwk = JSON.parse(member.publicKeyJwk) as JsonWebKey
      const wrapped = await wrapRoomKeyForMember(
        roomKey.rawBytes,
        activeIdentity.privateKey,
        memberJwk,
      )
      envelopes.push({
        userId: member.userId,
        wrappedKey: wrapped.wrappedKey,
        wrapIv: wrapped.wrapIv,
      })
    } catch {
      // Bỏ qua JWK không hợp lệ.
    }
  }

  if (envelopes.length === 0) return

  try {
    const updated = await e2eeApi.publishConversationKeys(conversationId, {
      keyVersion: keys.currentKeyVersion,
      senderPublicKeyJwk: senderPublicJwk,
      envelopes,
      distributeOnly: true,
    })
    conversationMetaCache.set(conversationId, updated)
  } catch {
    // Nếu có thành viên khác đã phân phối đồng thời hoặc vừa xoay khóa, bỏ qua im lặng.
  }
}

export const e2eeManager = {
  /** Khởi tạo trạng thái E2EE cho người dùng vừa đăng nhập / mở app. */
  async initForUser(userId: string): Promise<void> {
    const state = useE2eeStore.getState()
    if (activeIdentity?.userId === userId && state.status === 'ready') {
      return
    }
    if (initPromise) {
      return initPromise
    }

    initPromise = (async () => {
      useE2eeStore.getState().setStatus('loading', userId, null)
      let serverKey: UserE2eeKey | null = null
      try {
        serverKey = await e2eeApi.getMyKey()
        cachedServerKey = serverKey
      } catch (err) {
        if (err instanceof ApiError && err.code === 'E2EE_KEY_NOT_FOUND') {
          cachedServerKey = null
          activeIdentity = null
          useE2eeStore.getState().setStatus('needs_setup', userId, null)
          return
        }
        // Lỗi mạng tạm thời: thử đọc khóa cục bộ nếu có, ngược lại chuyển needs_unlock.
      }

      const local = await loadLocalE2eeKey(userId)
      if (local && (!serverKey || local.fingerprint === serverKey.keyFingerprint)) {
        try {
          const privateKey = await importPrivateKey(local.privateKeyJwk)
          activeIdentity = {
            userId,
            publicKeyJwk: local.publicKeyJwk,
            privateKey,
            fingerprint: local.fingerprint,
          }
          useE2eeStore.getState().setStatus('ready', userId, local.fingerprint)
          useE2eeStore.getState().bumpKeyRevision()
          return
        } catch {
          // Khóa cục bộ bị hỏng → yêu cầu mở khóa lại bằng PIN.
        }
      }

      if (serverKey) {
        useE2eeStore.getState().setStatus('needs_unlock', userId, serverKey.keyFingerprint)
      } else {
        useE2eeStore.getState().setStatus('needs_setup', userId, null)
      }
    })().finally(() => {
      initPromise = null
    })

    return initPromise
  },

  /** Tạo cặp khóa mới và mã hóa khóa riêng tư bằng mã PIN 6 số để sao lưu lên server. */
  async setupWithPin(userId: string, pin: string): Promise<void> {
    const pair = await generateIdentityKeyPair()
    const fingerprint = await computeKeyFingerprint(pair.publicKeyJwk)
    const backup = await encryptPrivateKeyWithPin(pair.privateKeyJwk, pin)
    const saved = await e2eeApi.upsertMyKey({
      publicKeyJwk: serializePublicJwk(pair.publicKeyJwk),
      encryptedPrivateKey: backup.encryptedPrivateKey,
      keySalt: backup.keySalt,
      keyIv: backup.keyIv,
      kdfIterations: backup.kdfIterations,
      keyFingerprint: fingerprint,
    })

    cachedServerKey = saved
    const privateKey = await importPrivateKey(pair.privateKeyJwk)
    activeIdentity = {
      userId,
      publicKeyJwk: pair.publicKeyJwk,
      privateKey,
      fingerprint,
    }
    await saveLocalE2eeKey({
      userId,
      publicKeyJwk: pair.publicKeyJwk,
      privateKeyJwk: pair.privateKeyJwk,
      fingerprint,
    })
    roomKeysCache.clear()
    conversationMetaCache.clear()
    useE2eeStore.getState().setStatus('ready', userId, fingerprint)
    useE2eeStore.getState().bumpKeyRevision()
  },

  /** Mở khóa cặp khóa từ bản sao lưu trên server bằng mã PIN trên thiết bị mới. */
  async unlockWithPin(userId: string, pin: string): Promise<void> {
    const serverKey = cachedServerKey ?? (await e2eeApi.getMyKey())
    cachedServerKey = serverKey

    const privateKeyJwk = await decryptPrivateKeyWithPin(
      {
        encryptedPrivateKey: serverKey.encryptedPrivateKey,
        keySalt: serverKey.keySalt,
        keyIv: serverKey.keyIv,
        kdfIterations: serverKey.kdfIterations,
      },
      pin,
    )
    const publicKeyJwk = JSON.parse(serverKey.publicKeyJwk) as JsonWebKey
    const privateKey = await importPrivateKey(privateKeyJwk)

    activeIdentity = {
      userId,
      publicKeyJwk,
      privateKey,
      fingerprint: serverKey.keyFingerprint,
    }
    await saveLocalE2eeKey({
      userId,
      publicKeyJwk,
      privateKeyJwk,
      fingerprint: serverKey.keyFingerprint,
    })
    useE2eeStore.getState().setStatus('ready', userId, serverKey.keyFingerprint)
    useE2eeStore.getState().bumpKeyRevision()
  },

  /** Đặt lại cặp khóa + mã PIN mới (dùng khi quên PIN cũ; chỉ đọc được tin nhắn mới từ thời điểm đổi). */
  async resetWithNewPin(userId: string, newPin: string): Promise<void> {
    await this.setupWithPin(userId, newPin)
  },

  /** Xóa toàn bộ khóa khỏi RAM & IndexedDB khi đăng xuất. */
  async clearSession(): Promise<void> {
    activeIdentity = null
    cachedServerKey = null
    initPromise = null
    roomKeysCache.clear()
    conversationMetaCache.clear()
    inFlightMetaLoad.clear()
    attachmentMetaByMediaId.clear()
    for (const url of decryptedMediaUrlCache.values()) {
      URL.revokeObjectURL(url)
    }
    decryptedMediaUrlCache.clear()
    inFlightMediaDecrypt.clear()
    await clearAllLocalE2eeKeys()
    useE2eeStore.getState().reset()
  },

  /** Xóa cache khóa của một hội thoại khi có thành viên vào/ra hoặc xoay khóa qua SignalR. */
  invalidateConversation(conversationId: string): void {
    conversationMetaCache.delete(conversationId)
    roomKeysCache.delete(conversationId)
    useE2eeStore.getState().bumpKeyRevision()
  },

  /** Đồng bộ trước khóa hội thoại (tự trao phong bì cho thành viên mới hoặc xoay khóa nếu có người rời). */
  async syncConversationKeys(conversationId: string): Promise<ConversationE2eeKeys | null> {
    if (!activeIdentity) return null
    const keys = await fetchAndCacheConversationKeys(conversationId, true)
    if (!keys) return null

    if (keys.currentKeyVersion > 0 && !keys.needsKeyRotation) {
      const currentKey = await unwrapEnvelopeVersion(conversationId, keys, keys.currentKeyVersion)
      if (currentKey) {
        await distributeMissingEnvelopes(conversationId, keys, currentKey)
      }
    } else if (keys.needsKeyRotation) {
      try {
        await createAndPublishRoomKey(conversationId, keys.currentKeyVersion + 1, keys)
      } catch {
        // Nếu người khác vừa xoay đồng thời thì tải lại.
        await fetchAndCacheConversationKeys(conversationId, true)
      }
    }

    return conversationMetaCache.get(conversationId) ?? keys
  },

  /** Lấy khóa AES-256 hiện tại để mã hóa tin gửi đi (tự khởi tạo hoặc xoay khóa nếu cần). */
  async ensureConversationSendKey(
    conversationId: string,
  ): Promise<{ keyVersion: number; aesKey: CryptoKey }> {
    if (!activeIdentity) {
      throw new Error('E2EE_NOT_READY')
    }

    let keys = await fetchAndCacheConversationKeys(conversationId, true)
    if (!keys) {
      throw new Error('CONVERSATION_NOT_FOUND')
    }

    if (keys.currentKeyVersion === 0 || keys.needsKeyRotation) {
      try {
        return await createAndPublishRoomKey(conversationId, keys.currentKeyVersion + 1, keys)
      } catch (err) {
        if (err instanceof ApiError && err.code === 'E2EE_KEY_VERSION_CONFLICT') {
          keys = await fetchAndCacheConversationKeys(conversationId, true)
        } else {
          throw err
        }
      }
    }

    if (!keys) {
      throw new Error('CONVERSATION_NOT_FOUND')
    }

    const currentKey = await unwrapEnvelopeVersion(conversationId, keys, keys.currentKeyVersion)
    if (currentKey) {
      await distributeMissingEnvelopes(conversationId, keys, currentKey)
      return { keyVersion: keys.currentKeyVersion, aesKey: currentKey.aesKey }
    }

    // Trường hợp người dùng mới thiết lập PIN nhưng chưa được thành viên khác chia sẻ khóa cũ:
    // xoay lên phiên bản mới để gửi ngay được tin mới.
    try {
      return await createAndPublishRoomKey(conversationId, keys.currentKeyVersion + 1, keys)
    } catch (err) {
      if (err instanceof ApiError && err.code === 'E2EE_KEY_VERSION_CONFLICT') {
        const refreshed = await fetchAndCacheConversationKeys(conversationId, true)
        if (refreshed) {
          const retried = await unwrapEnvelopeVersion(
            conversationId,
            refreshed,
            refreshed.currentKeyVersion,
          )
          if (retried) {
            return { keyVersion: refreshed.currentKeyVersion, aesKey: retried.aesKey }
          }
        }
      }
      throw err
    }
  },

  /** Mã hóa nội dung tin nhắn và metadata tệp đính kèm trước khi gọi API gửi/sửa. */
  async encryptMessage(
    conversationId: string,
    payload: E2eeMessagePlainPayload,
  ): Promise<string> {
    const { keyVersion, aesKey } = await this.ensureConversationSendKey(conversationId)
    return encryptMessagePayload(aesKey, keyVersion, payload)
  },

  /** Giải mã nội dung tin nhắn (trả về chữ rõ + metadata tệp đính kèm). */
  async decryptMessage(
    conversationId: string,
    content: string | null | undefined,
    isEncrypted?: boolean,
  ): Promise<DecryptedMessageResult> {
    if (!content) {
      return { text: '', attachments: [], failed: false, encrypted: Boolean(isEncrypted) }
    }

    const envelope = parseE2eeEnvelope(content)
    if (!isEncrypted && !envelope) {
      return { text: content, attachments: [], failed: false, encrypted: false }
    }

    if (!envelope) {
      return { text: '', attachments: [], failed: true, encrypted: true }
    }

    if (!activeIdentity) {
      return { text: '', attachments: [], failed: true, encrypted: true }
    }

    let roomKey = roomKeysCache.get(conversationId)?.get(envelope.kv) ?? null
    if (!roomKey) {
      let keys = await fetchAndCacheConversationKeys(conversationId, false)
      if (keys) {
        roomKey = await unwrapEnvelopeVersion(conversationId, keys, envelope.kv)
      }
      if (!roomKey) {
        keys = await fetchAndCacheConversationKeys(conversationId, true)
        if (keys) {
          roomKey = await unwrapEnvelopeVersion(conversationId, keys, envelope.kv)
        }
      }
    }

    if (!roomKey) {
      return { text: '', attachments: [], failed: true, encrypted: true }
    }

    try {
      const plain = await decryptMessagePayload(roomKey.aesKey, envelope)
      const attachments = plain.attachments ?? []
      for (const att of attachments) {
        if (att.mediaId) {
          attachmentMetaByMediaId.set(att.mediaId, att)
        }
      }
      return {
        text: plain.text ?? '',
        attachments,
        failed: false,
        encrypted: true,
      }
    } catch {
      return { text: '', attachments: [], failed: true, encrypted: true }
    }
  },

  /** Tải tệp `.cenc` đã mã hóa từ Cloudinary/Local, giải mã bằng khóa riêng của tệp và trả về ObjectURL. */
  async resolveEncryptedMediaUrl(
    mediaId: string,
    encryptedUrl: string,
    meta: EncryptedAttachmentMeta,
  ): Promise<string> {
    const cached = decryptedMediaUrlCache.get(mediaId)
    if (cached) return cached

    const existing = inFlightMediaDecrypt.get(mediaId)
    if (existing) return existing

    const promise = (async () => {
      const response = await fetch(encryptedUrl)
      if (!response.ok) {
        throw new Error(`Failed to fetch encrypted media (${response.status})`)
      }
      const cipherBuffer = await response.arrayBuffer()
      const blob = await decryptCencToBlob(cipherBuffer, meta.key, meta.iv, meta.mimeType)
      const objectUrl = URL.createObjectURL(blob)
      decryptedMediaUrlCache.set(mediaId, objectUrl)
      return objectUrl
    })().finally(() => {
      inFlightMediaDecrypt.delete(mediaId)
    })

    inFlightMediaDecrypt.set(mediaId, promise)
    return promise
  },

  /** Lấy metadata giải mã tệp đã lưu tạm từ lịch sử tin nhắn (dùng cho Panel Media của hội thoại). */
  getCachedAttachmentMeta(mediaId: string): EncryptedAttachmentMeta | undefined {
    return attachmentMetaByMediaId.get(mediaId)
  },

  /** Lưu trước ObjectURL (từ chính file vừa chọn) để người gửi xem trước ngay không phải tải lại từ cloud. */
  seedLocalDecryptedPreview(
    mediaId: string,
    localUrl: string,
    meta: EncryptedAttachmentMeta,
  ): void {
    attachmentMetaByMediaId.set(mediaId, meta)
    if (!decryptedMediaUrlCache.has(mediaId)) {
      decryptedMediaUrlCache.set(mediaId, localUrl)
    }
  },
}
