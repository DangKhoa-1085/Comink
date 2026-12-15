/** Trạng thái UI/phiên cho Mã hóa đầu cuối (Zustand — chỉ giữ state đồng bộ giao diện). */
import { create } from 'zustand'

export type E2eeStatus = 'idle' | 'loading' | 'needs_setup' | 'needs_unlock' | 'ready'

interface E2eeState {
  status: E2eeStatus
  userId: string | null
  fingerprint: string | null
  /** Tăng mỗi khi mở khóa hoặc nhận SignalR ConversationKeyUpdated để ép các tin nhắn giải mã lại. */
  keyRevision: number
  setStatus: (status: E2eeStatus, userId?: string | null, fingerprint?: string | null) => void
  bumpKeyRevision: () => void
  reset: () => void
}

export const useE2eeStore = create<E2eeState>((set) => ({
  status: 'idle',
  userId: null,
  fingerprint: null,
  keyRevision: 0,

  setStatus: (status, userId, fingerprint) =>
    set((state) => ({
      status,
      userId: userId !== undefined ? userId : state.userId,
      fingerprint: fingerprint !== undefined ? fingerprint : state.fingerprint,
    })),

  bumpKeyRevision: () => set((state) => ({ keyRevision: state.keyRevision + 1 })),

  reset: () => set({ status: 'idle', userId: null, fingerprint: null, keyRevision: 0 }),
}))
