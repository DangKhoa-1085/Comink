/** React hooks tự động giải mã tin nhắn E2EE và tệp đính kèm `.cenc` theo trạng thái khóa hiện tại. */
import { useEffect, useState } from 'react'
import { parseE2eeEnvelope, type EncryptedAttachmentMeta } from '../lib/e2eeCrypto'
import { e2eeManager, type DecryptedMessageResult } from '../lib/e2eeManager'
import { useE2eeStore } from '../stores/e2eeStore'

export interface DecryptedHookResult extends DecryptedMessageResult {
  decrypting: boolean
}

export function useDecryptedMessage(
  conversationId: string,
  content: string | null | undefined,
  isEncrypted?: boolean,
): DecryptedHookResult {
  const keyRevision = useE2eeStore((s) => s.keyRevision)
  const status = useE2eeStore((s) => s.status)
  const needsAsyncDecrypt = Boolean(content) && (Boolean(isEncrypted) || Boolean(parseE2eeEnvelope(content)))
  const cacheKey = `${conversationId}|${status}|${keyRevision}|${isEncrypted ? '1' : '0'}|${content ?? ''}`

  const [resolved, setResolved] = useState<{ key: string; result: DecryptedMessageResult } | null>(
    null,
  )

  useEffect(() => {
    if (!needsAsyncDecrypt) {
      return
    }

    let cancelled = false
    void e2eeManager.decryptMessage(conversationId, content, isEncrypted).then((result) => {
      if (!cancelled) {
        setResolved({ key: cacheKey, result })
      }
    })

    return () => {
      cancelled = true
    }
  }, [cacheKey, content, conversationId, isEncrypted, needsAsyncDecrypt])

  if (!needsAsyncDecrypt) {
    return {
      text: content ?? '',
      attachments: [],
      failed: false,
      encrypted: false,
      decrypting: false,
    }
  }

  if (resolved?.key === cacheKey) {
    return { ...resolved.result, decrypting: false }
  }

  return {
    text: '',
    attachments: [],
    failed: false,
    encrypted: true,
    decrypting: true,
  }
}

export function useDecryptedMediaUrl(
  mediaId: string,
  encryptedUrl: string,
  isEncrypted: boolean,
  meta: EncryptedAttachmentMeta | undefined,
): { url: string | null; loading: boolean; error: boolean } {
  const cacheKey = `${mediaId}|${encryptedUrl}|${meta?.iv ?? ''}`
  const [state, setState] = useState<{ key: string; url: string | null; error: boolean } | null>(
    null,
  )

  useEffect(() => {
    if (!isEncrypted || !meta) {
      return
    }

    let cancelled = false
    void e2eeManager
      .resolveEncryptedMediaUrl(mediaId, encryptedUrl, meta)
      .then((objectUrl) => {
        if (!cancelled) {
          setState({ key: cacheKey, url: objectUrl, error: false })
        }
      })
      .catch(() => {
        if (!cancelled) {
          setState({ key: cacheKey, url: null, error: true })
        }
      })

    return () => {
      cancelled = true
    }
  }, [cacheKey, encryptedUrl, isEncrypted, mediaId, meta])

  if (!isEncrypted) {
    return { url: encryptedUrl, loading: false, error: false }
  }

  if (!meta) {
    return { url: null, loading: false, error: false }
  }

  if (state?.key === cacheKey) {
    return { url: state.url, loading: false, error: state.error }
  }

  return { url: null, loading: true, error: false }
}
