/**
 * Quản lý hàng đợi thông báo nổi khi có tin nhắn mới và cài đặt bật/tắt của người dùng.
 * Chỉ lưu trạng thái UI/cài đặt cục bộ nên dùng Zustand + localStorage.
 */
import { create } from 'zustand'

const ALERTS_ENABLED_KEY = 'comink.messageAlertsEnabled'
const SOUND_ENABLED_KEY = 'comink.messageAlertSoundEnabled'
const AUTO_DISMISS_MS = 5000
const MAX_VISIBLE_ALERTS = 3

export interface MessageAlertItem {
  id: string
  conversationId: string
  senderName: string
  senderAvatarUrl: string | null
  groupTitle: string | null
  preview: string
  createdAt: string
}

interface MessageAlertState {
  alerts: MessageAlertItem[]
  enabled: boolean
  soundEnabled: boolean
  pushAlert: (item: MessageAlertItem) => void
  dismissAlert: (id: string) => void
  dismissConversation: (conversationId: string) => void
  clearAll: () => void
  setEnabled: (enabled: boolean) => void
  setSoundEnabled: (soundEnabled: boolean) => void
}

const dismissTimers = new Map<string, ReturnType<typeof setTimeout>>()

function readBoolSetting(key: string, fallback: boolean): boolean {
  try {
    const raw = window.localStorage.getItem(key)
    if (raw === 'false') {
      return false
    }
    if (raw === 'true') {
      return true
    }
    return fallback
  } catch {
    return fallback
  }
}

function writeBoolSetting(key: string, value: boolean): void {
  try {
    window.localStorage.setItem(key, value ? 'true' : 'false')
  } catch {
    // Bỏ qua nếu trình duyệt chặn localStorage (ví dụ chế độ riêng tư chặt).
  }
}

function clearTimerFor(id: string): void {
  const timer = dismissTimers.get(id)
  if (timer !== undefined) {
    clearTimeout(timer)
    dismissTimers.delete(id)
  }
}

export const useMessageAlertStore = create<MessageAlertState>((set, get) => ({
  alerts: [],
  enabled: readBoolSetting(ALERTS_ENABLED_KEY, true),
  soundEnabled: readBoolSetting(SOUND_ENABLED_KEY, true),

  pushAlert(item) {
    if (!get().enabled) {
      return
    }

    const current = get().alerts
    if (current.some((existing) => existing.id === item.id)) {
      return
    }

    const next = [item, ...current]
    const kept = next.slice(0, MAX_VISIBLE_ALERTS)
    const dropped = next.slice(MAX_VISIBLE_ALERTS)
    for (const removed of dropped) {
      clearTimerFor(removed.id)
    }

    clearTimerFor(item.id)
    const timer = setTimeout(() => {
      get().dismissAlert(item.id)
    }, AUTO_DISMISS_MS)
    dismissTimers.set(item.id, timer)

    set({ alerts: kept })
  },

  dismissAlert(id) {
    clearTimerFor(id)
    set((state) => ({
      alerts: state.alerts.filter((item) => item.id !== id),
    }))
  },

  dismissConversation(conversationId) {
    const current = get().alerts
    if (!current.some((item) => item.conversationId === conversationId)) {
      return
    }

    for (const item of current) {
      if (item.conversationId === conversationId) {
        clearTimerFor(item.id)
      }
    }

    set((state) => ({
      alerts: state.alerts.filter((item) => item.conversationId !== conversationId),
    }))
  },

  clearAll() {
    for (const timer of dismissTimers.values()) {
      clearTimeout(timer)
    }
    dismissTimers.clear()
    set({ alerts: [] })
  },

  setEnabled(enabled) {
    writeBoolSetting(ALERTS_ENABLED_KEY, enabled)
    if (!enabled) {
      get().clearAll()
    }
    set({ enabled })
  },

  setSoundEnabled(soundEnabled) {
    writeBoolSetting(SOUND_ENABLED_KEY, soundEnabled)
    set({ soundEnabled })
  },
}))
