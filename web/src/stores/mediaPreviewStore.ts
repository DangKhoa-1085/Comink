import { create } from 'zustand'

export interface MediaPreviewItem {
  kind: 'Video' | 'File'
  url: string
  filename?: string | null
  mimeType?: string | null
  sizeBytes?: number
  durationSeconds?: number | null
  width?: number | null
  height?: number | null
  senderName?: string | null
  createdAt?: string | null
}

interface MediaPreviewState {
  item: MediaPreviewItem | null
  openPreview: (item: MediaPreviewItem) => void
  close: () => void
}

/** Trạng thái mở modal xem trước Video / Tài liệu toàn cục. */
export const useMediaPreviewStore = create<MediaPreviewState>((set) => ({
  item: null,
  openPreview: (item) => set({ item }),
  close: () => set({ item: null }),
}))

export const mediaPreview = {
  openPreview: (item: MediaPreviewItem) => useMediaPreviewStore.getState().openPreview(item),
  close: () => useMediaPreviewStore.getState().close(),
}
