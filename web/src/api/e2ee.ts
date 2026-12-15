/** Gọi API quản lý khóa mã hóa đầu cuối (E2EE) — `/api/e2ee`. */
import { http } from '../lib/http'

export interface UserE2eeKey {
  userId: string
  publicKeyJwk: string
  encryptedPrivateKey: string
  keySalt: string
  keyIv: string
  kdfIterations: number
  keyFingerprint: string
  updatedAt: string
}

export interface UpsertUserE2eeKeyPayload {
  publicKeyJwk: string
  encryptedPrivateKey: string
  keySalt: string
  keyIv: string
  kdfIterations: number
  keyFingerprint: string
}

export interface ConversationE2eeEnvelope {
  keyVersion: number
  wrappedKey: string
  wrapIv: string
  senderPublicKeyJwk: string
  createdBy: string
  createdAt: string
}

export interface ConversationE2eeMemberKey {
  userId: string
  displayName: string
  publicKeyJwk: string | null
  keyFingerprint: string | null
  hasCurrentKeyEnvelope: boolean
}

export interface ConversationE2eeKeys {
  conversationId: string
  currentKeyVersion: number
  needsKeyRotation: boolean
  myEnvelopes: ConversationE2eeEnvelope[]
  members: ConversationE2eeMemberKey[]
}

export interface PublishConversationE2eeKeysPayload {
  keyVersion: number
  senderPublicKeyJwk: string
  envelopes: {
    userId: string
    wrappedKey: string
    wrapIv: string
  }[]
  distributeOnly?: boolean
}

export interface ConversationKeyUpdatedEvent {
  conversationId: string
  keyVersion: number
  needsRotation: boolean
}

export const e2eeApi = {
  async getMyKey(): Promise<UserE2eeKey> {
    const { data } = await http.get<UserE2eeKey>('/api/e2ee/keys/me')
    return data
  },

  async upsertMyKey(payload: UpsertUserE2eeKeyPayload): Promise<UserE2eeKey> {
    const { data } = await http.put<UserE2eeKey>('/api/e2ee/keys', payload)
    return data
  },

  async getConversationKeys(conversationId: string): Promise<ConversationE2eeKeys> {
    const { data } = await http.get<ConversationE2eeKeys>(
      `/api/e2ee/conversations/${conversationId}/keys`,
    )
    return data
  },

  async publishConversationKeys(
    conversationId: string,
    payload: PublishConversationE2eeKeysPayload,
  ): Promise<ConversationE2eeKeys> {
    const { data } = await http.post<ConversationE2eeKeys>(
      `/api/e2ee/conversations/${conversationId}/keys`,
      payload,
    )
    return data
  },
}
