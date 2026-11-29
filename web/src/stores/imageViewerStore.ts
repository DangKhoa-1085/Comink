/** Store dùng chung toàn app để mở trình xem & phóng to ảnh (Lightbox) từ mọi màn hình. */
import { create } from 'zustand'

export interface ViewerImageItem {
  url: string
  alt?: string | null
  caption?: string | null
  senderName?: string | null
  createdAt?: string | null
  messageId?: string | null
}

type JumpHandler = ((messageId: string) => void) | null

interface ImageViewerState {
  isOpen: boolean
  items: ViewerImageItem[]
  index: number
  onJumpToMessage: JumpHandler
  openImage: (item: ViewerImageItem, onJumpToMessage?: JumpHandler) => void
  openGallery: (
    items: ViewerImageItem[],
    startIndex?: number,
    onJumpToMessage?: JumpHandler,
  ) => void
  setIndex: (index: number) => void
  close: () => void
}

export const useImageViewerStore = create<ImageViewerState>((set) => ({
  isOpen: false,
  items: [],
  index: 0,
  onJumpToMessage: null,

  openImage: (item, onJumpToMessage = null) =>
    set({
      isOpen: true,
      items: [item],
      index: 0,
      onJumpToMessage,
    }),

  openGallery: (items, startIndex = 0, onJumpToMessage = null) => {
    if (items.length === 0) {
      return
    }
    const clamped = Math.max(0, Math.min(startIndex, items.length - 1))
    set({
      isOpen: true,
      items,
      index: clamped,
      onJumpToMessage,
    })
  },

  setIndex: (index) =>
    set((state) => {
      if (state.items.length === 0) {
        return state
      }
      const clamped = Math.max(0, Math.min(index, state.items.length - 1))
      return { index: clamped }
    }),

  close: () =>
    set({
      isOpen: false,
      items: [],
      index: 0,
      onJumpToMessage: null,
    }),
}))

/** Hàm tiện ích gọi nhanh trình xem ảnh ở bất kỳ component nào. */
export const imageViewer = {
  openImage: (item: ViewerImageItem, onJumpToMessage: JumpHandler = null) =>
    useImageViewerStore.getState().openImage(item, onJumpToMessage),
  openGallery: (
    items: ViewerImageItem[],
    startIndex = 0,
    onJumpToMessage: JumpHandler = null,
  ) => useImageViewerStore.getState().openGallery(items, startIndex, onJumpToMessage),
  close: () => useImageViewerStore.getState().close(),
}
