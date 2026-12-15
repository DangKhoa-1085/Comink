/** Lưu trữ khóa E2EE đã mở khóa cục bộ theo từng người dùng trong IndexedDB trình duyệt. */
import type { E2eeKeyPairJwk } from './e2eeCrypto'

const DB_NAME = 'comink_e2ee_v1'
const STORE_NAME = 'identity_keys'

export interface StoredLocalE2eeKey extends E2eeKeyPairJwk {
  userId: string
  fingerprint: string
}

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    if (typeof indexedDB === 'undefined') {
      reject(new Error('IndexedDB unavailable'))
      return
    }
    const req = indexedDB.open(DB_NAME, 1)
    req.onupgradeneeded = () => {
      const db = req.result
      if (!db.objectStoreNames.contains(STORE_NAME)) {
        db.createObjectStore(STORE_NAME, { keyPath: 'userId' })
      }
    }
    req.onsuccess = () => resolve(req.result)
    req.onerror = () => reject(req.error)
  })
}

export async function loadLocalE2eeKey(userId: string): Promise<StoredLocalE2eeKey | null> {
  try {
    const db = await openDb()
    return await new Promise<StoredLocalE2eeKey | null>((resolve) => {
      const tx = db.transaction(STORE_NAME, 'readonly')
      const store = tx.objectStore(STORE_NAME)
      const req = store.get(userId)
      req.onsuccess = () => resolve((req.result as StoredLocalE2eeKey | undefined) ?? null)
      req.onerror = () => resolve(null)
    })
  } catch {
    return null
  }
}

export async function saveLocalE2eeKey(record: StoredLocalE2eeKey): Promise<void> {
  try {
    const db = await openDb()
    await new Promise<void>((resolve) => {
      const tx = db.transaction(STORE_NAME, 'readwrite')
      const store = tx.objectStore(STORE_NAME)
      store.put(record)
      tx.oncomplete = () => resolve()
      tx.onerror = () => resolve()
    })
  } catch {
    // Bỏ qua nếu trình duyệt chặn IndexedDB (ví dụ chế độ riêng tư nghiêm ngặt).
  }
}

export async function clearAllLocalE2eeKeys(): Promise<void> {
  try {
    const db = await openDb()
    await new Promise<void>((resolve) => {
      const tx = db.transaction(STORE_NAME, 'readwrite')
      tx.objectStore(STORE_NAME).clear()
      tx.oncomplete = () => resolve()
      tx.onerror = () => resolve()
    })
  } catch {
    // Bỏ qua lỗi khi xóa khóa cục bộ lúc đăng xuất.
  }
}
