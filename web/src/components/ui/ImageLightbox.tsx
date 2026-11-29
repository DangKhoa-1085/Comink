import { useCallback, useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useTranslation } from 'react-i18next'
import {
  ChevronLeft,
  ChevronRight,
  Download,
  MessageSquare,
  RotateCcw,
  RotateCw,
  X,
  ZoomIn,
  ZoomOut,
} from 'lucide-react'
import { timeAgo } from '../../lib/format'
import { cn } from '../../lib/utils'
import { useImageViewerStore, type ViewerImageItem } from '../../stores/imageViewerStore'

const MIN_SCALE = 1
const MAX_SCALE = 4
const ZOOM_STEP = 0.5

interface ImageZoomBadgeProps {
  position?: 'top-right' | 'bottom-right' | 'top-left' | 'compact-top-right'
  size?: 'md' | 'sm' | 'xs'
}

const BADGE_POSITION: Record<NonNullable<ImageZoomBadgeProps['position']>, string> = {
  'top-right': 'right-2.5 top-2.5',
  'bottom-right': 'bottom-2.5 right-2.5',
  'top-left': 'left-3 top-3',
  'compact-top-right': 'right-1.5 top-1.5',
}

const BADGE_SIZE: Record<NonNullable<ImageZoomBadgeProps['size']>, { box: string; icon: string }> = {
  md: { box: 'h-8 w-8', icon: 'h-4 w-4' },
  sm: { box: 'h-7 w-7', icon: 'h-3.5 w-3.5' },
  xs: { box: 'h-6 w-6', icon: 'h-3 w-3' },
}

/** Huy hiệu kính lúp tròn mờ ở góc ảnh (Kiểu A, chỉ icon không chữ) hiện lên khi rê chuột vào `group`. */
export function ImageZoomBadge({ position = 'top-right', size = 'md' }: ImageZoomBadgeProps) {
  const dims = BADGE_SIZE[size]
  return (
    <span
      aria-hidden="true"
      className={cn(
        'pointer-events-none absolute flex items-center justify-center rounded-full bg-black/60 text-white opacity-0 shadow-md backdrop-blur-sm transition-opacity duration-150 group-hover:opacity-100',
        BADGE_POSITION[position],
        dims.box,
      )}
    >
      <ZoomIn className={dims.icon} />
    </span>
  )
}

/** Lớp kính lúp tròn mờ ở chính giữa avatar lớn khi rê chuột vào `group`. */
export function AvatarZoomOverlay() {
  return (
    <span
      aria-hidden="true"
      className="pointer-events-none absolute inset-0 flex items-center justify-center rounded-full bg-black/35 text-white opacity-0 transition-opacity duration-150 group-hover:opacity-100"
    >
      <ZoomIn className="h-5 w-5" />
    </span>
  )
}

/** Trình xem ảnh toàn màn hình hỗ trợ zoom, kéo di chuyển ảnh, xoay 90°, tải xuống và chuyển ảnh. */
export function ImageLightbox() {
  const isOpen = useImageViewerStore((state) => state.isOpen)
  const items = useImageViewerStore((state) => state.items)
  const index = useImageViewerStore((state) => state.index)
  const setIndex = useImageViewerStore((state) => state.setIndex)
  const close = useImageViewerStore((state) => state.close)
  const onJumpToMessage = useImageViewerStore((state) => state.onJumpToMessage)

  if (!isOpen || items.length === 0) {
    return null
  }

  const safeIndex = Math.max(0, Math.min(index, items.length - 1))
  const current = items[safeIndex]

  return createPortal(
    <LightboxStage
      key={`${current.url}-${safeIndex}`}
      items={items}
      current={current}
      index={safeIndex}
      onSelectIndex={setIndex}
      onClose={close}
      onJumpToMessage={onJumpToMessage}
    />,
    document.body,
  )
}

interface LightboxStageProps {
  items: ViewerImageItem[]
  current: ViewerImageItem
  index: number
  onSelectIndex: (index: number) => void
  onClose: () => void
  onJumpToMessage: ((messageId: string) => void) | null
}

function LightboxStage({
  items,
  current,
  index,
  onSelectIndex,
  onClose,
  onJumpToMessage,
}: LightboxStageProps) {
  const { t, i18n } = useTranslation()
  const [scale, setScale] = useState(1)
  const [rotation, setRotation] = useState(0)
  const [offset, setOffset] = useState({ x: 0, y: 0 })
  const [dragging, setDragging] = useState(false)
  const dragOriginRef = useRef<{ x: number; y: number; ox: number; oy: number } | null>(null)

  const clampScale = (next: number) => Math.max(MIN_SCALE, Math.min(MAX_SCALE, next))

  const zoomTo = useCallback((nextScale: number) => {
    const clamped = clampScale(Number(nextScale.toFixed(2)))
    setScale(clamped)
    if (clamped <= 1) {
      setOffset({ x: 0, y: 0 })
    }
  }, [])

  const resetTransform = useCallback(() => {
    setScale(1)
    setRotation(0)
    setOffset({ x: 0, y: 0 })
  }, [])

  const hasPrev = items.length > 1
  const goPrev = useCallback(() => {
    if (items.length <= 1) return
    onSelectIndex((index - 1 + items.length) % items.length)
  }, [index, items.length, onSelectIndex])

  const goNext = useCallback(() => {
    if (items.length <= 1) return
    onSelectIndex((index + 1) % items.length)
  }, [index, items.length, onSelectIndex])

  useEffect(() => {
    const prevOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        onClose()
      } else if (event.key === 'ArrowLeft') {
        event.preventDefault()
        goPrev()
      } else if (event.key === 'ArrowRight') {
        event.preventDefault()
        goNext()
      } else if (event.key === '+' || event.key === '=') {
        event.preventDefault()
        setScale((prev) => clampScale(Number((prev + ZOOM_STEP).toFixed(2))))
      } else if (event.key === '-') {
        event.preventDefault()
        setScale((prev) => {
          const next = clampScale(Number((prev - ZOOM_STEP).toFixed(2)))
          if (next <= 1) {
            setOffset({ x: 0, y: 0 })
          }
          return next
        })
      } else if (event.key === '0') {
        event.preventDefault()
        resetTransform()
      }
    }

    window.addEventListener('keydown', onKeyDown)
    return () => {
      document.body.style.overflow = prevOverflow
      window.removeEventListener('keydown', onKeyDown)
    }
  }, [goNext, goPrev, onClose, resetTransform])

  const handleWheel = (event: React.WheelEvent<HTMLDivElement>) => {
    event.preventDefault()
    const delta = event.deltaY < 0 ? 0.25 : -0.25
    zoomTo(scale + delta)
  }

  const handleDoubleClick = (event: React.MouseEvent<HTMLDivElement>) => {
    event.stopPropagation()
    if (scale > 1) {
      zoomTo(1)
    } else {
      zoomTo(2.5)
    }
  }

  const handlePointerDown = (event: React.PointerEvent<HTMLImageElement>) => {
    if (scale <= 1) {
      return
    }
    event.preventDefault()
    event.currentTarget.setPointerCapture(event.pointerId)
    dragOriginRef.current = {
      x: event.clientX,
      y: event.clientY,
      ox: offset.x,
      oy: offset.y,
    }
    setDragging(true)
  }

  const handlePointerMove = (event: React.PointerEvent<HTMLImageElement>) => {
    const origin = dragOriginRef.current
    if (!origin) {
      return
    }
    setOffset({
      x: origin.ox + (event.clientX - origin.x),
      y: origin.oy + (event.clientY - origin.y),
    })
  }

  const handlePointerUp = (event: React.PointerEvent<HTMLImageElement>) => {
    if (dragOriginRef.current) {
      dragOriginRef.current = null
      setDragging(false)
      if (event.currentTarget.hasPointerCapture(event.pointerId)) {
        event.currentTarget.releasePointerCapture(event.pointerId)
      }
    }
  }

  const canJumpToMessage = Boolean(current.messageId && onJumpToMessage)
  const isTransformed = scale !== 1 || rotation !== 0

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label={t('lightbox.title')}
      className="fixed inset-0 z-[120] flex flex-col bg-black/92 text-white backdrop-blur-sm select-none"
    >
      {/* Thanh công cụ trên */}
      <header className="flex h-14 shrink-0 items-center justify-between gap-3 border-b border-white/10 bg-black/40 px-3 sm:px-5">
        <div className="flex min-w-0 items-center gap-3">
          {items.length > 1 && (
            <span className="shrink-0 rounded-full bg-white/10 px-2.5 py-1 text-xs font-semibold tabular-nums text-slate-200">
              {index + 1} / {items.length}
            </span>
          )}
          <div className="min-w-0">
            {current.senderName && (
              <p className="truncate text-sm font-semibold text-white">{current.senderName}</p>
            )}
            {current.createdAt && (
              <p className="truncate text-xs text-slate-400">
                {timeAgo(current.createdAt, i18n.language)}
              </p>
            )}
          </div>
        </div>

        <div className="flex shrink-0 items-center gap-1 sm:gap-1.5">
          <button
            type="button"
            onClick={() => zoomTo(scale - ZOOM_STEP)}
            disabled={scale <= MIN_SCALE}
            title={t('lightbox.zoom_out')}
            aria-label={t('lightbox.zoom_out')}
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-200 transition hover:bg-white/15 disabled:opacity-40"
          >
            <ZoomOut className="h-4 w-4" />
          </button>

          <span className="min-w-[44px] text-center text-xs font-semibold tabular-nums text-slate-200">
            {Math.round(scale * 100)}%
          </span>

          <button
            type="button"
            onClick={() => zoomTo(scale + ZOOM_STEP)}
            disabled={scale >= MAX_SCALE}
            title={t('lightbox.zoom_in')}
            aria-label={t('lightbox.zoom_in')}
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-200 transition hover:bg-white/15 disabled:opacity-40"
          >
            <ZoomIn className="h-4 w-4" />
          </button>

          <button
            type="button"
            onClick={() => setRotation((prev) => (prev + 90) % 360)}
            title={t('lightbox.rotate')}
            aria-label={t('lightbox.rotate')}
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-200 transition hover:bg-white/15"
          >
            <RotateCw className="h-4 w-4" />
          </button>

          {isTransformed && (
            <button
              type="button"
              onClick={resetTransform}
              title={t('lightbox.reset')}
              aria-label={t('lightbox.reset')}
              className="flex h-9 w-9 items-center justify-center rounded-xl text-sky-300 transition hover:bg-white/15"
            >
              <RotateCcw className="h-4 w-4" />
            </button>
          )}

          {canJumpToMessage && (
            <button
              type="button"
              onClick={() => {
                const targetId = current.messageId!
                onClose()
                onJumpToMessage?.(targetId)
              }}
              title={t('lightbox.jump_to_message')}
              aria-label={t('lightbox.jump_to_message')}
              className="flex h-9 items-center gap-1.5 rounded-xl bg-white/10 px-2.5 text-xs font-semibold text-white transition hover:bg-white/20"
            >
              <MessageSquare className="h-3.5 w-3.5" />
              <span className="hidden md:inline">{t('lightbox.jump_to_message')}</span>
            </button>
          )}

          <a
            href={current.url}
            target="_blank"
            rel="noopener noreferrer"
            download
            title={t('lightbox.download')}
            aria-label={t('lightbox.download')}
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-200 transition hover:bg-white/15"
          >
            <Download className="h-4 w-4" />
          </a>

          <button
            type="button"
            onClick={onClose}
            title={t('lightbox.close')}
            aria-label={t('lightbox.close')}
            className="ml-1 flex h-9 w-9 items-center justify-center rounded-xl bg-white/10 text-white transition hover:bg-rose-600"
          >
            <X className="h-4 w-4" />
          </button>
        </div>
      </header>

      {/* Khung chính hiển thị & zoom ảnh */}
      <div
        onWheel={handleWheel}
        onClick={(event) => {
          if (event.target === event.currentTarget) {
            onClose()
          }
        }}
        className="relative flex min-h-0 flex-1 items-center justify-center overflow-hidden p-4 sm:p-8"
      >
        {hasPrev && (
          <button
            type="button"
            onClick={(event) => {
              event.stopPropagation()
              goPrev()
            }}
            title={t('lightbox.prev')}
            aria-label={t('lightbox.prev')}
            className="absolute left-3 top-1/2 z-10 flex h-10 w-10 -translate-y-1/2 items-center justify-center rounded-full bg-black/55 text-white backdrop-blur-sm transition hover:bg-black/85"
          >
            <ChevronLeft className="h-5 w-5" />
          </button>
        )}

        <img
          src={current.url}
          alt={current.alt ?? current.caption ?? ''}
          draggable={false}
          onClick={(event) => event.stopPropagation()}
          onDoubleClick={handleDoubleClick}
          onPointerDown={handlePointerDown}
          onPointerMove={handlePointerMove}
          onPointerUp={handlePointerUp}
          onPointerCancel={handlePointerUp}
          style={{
            transform: `translate3d(${offset.x}px, ${offset.y}px, 0) scale(${scale}) rotate(${rotation}deg)`,
          }}
          className={cn(
            'max-h-full max-w-full rounded-lg object-contain shadow-2xl',
            !dragging && 'transition-transform duration-150 ease-out',
            scale > 1
              ? dragging
                ? 'cursor-grabbing'
                : 'cursor-grab'
              : 'cursor-zoom-in',
          )}
        />

        {hasPrev && (
          <button
            type="button"
            onClick={(event) => {
              event.stopPropagation()
              goNext()
            }}
            title={t('lightbox.next')}
            aria-label={t('lightbox.next')}
            className="absolute right-3 top-1/2 z-10 flex h-10 w-10 -translate-y-1/2 items-center justify-center rounded-full bg-black/55 text-white backdrop-blur-sm transition hover:bg-black/85"
          >
            <ChevronRight className="h-5 w-5" />
          </button>
        )}
      </div>

      {/* Chân trang: chú thích + dải ảnh thu nhỏ */}
      {(current.caption || items.length > 1) && (
        <footer className="shrink-0 space-y-2 border-t border-white/10 bg-black/50 px-4 py-2.5 text-center">
          {current.caption && (
            <p className="mx-auto max-w-2xl line-clamp-2 text-xs text-slate-200 sm:text-sm">
              {current.caption}
            </p>
          )}
          {items.length > 1 && (
            <div className="mx-auto flex max-w-full items-center justify-center gap-1.5 overflow-x-auto pb-0.5">
              {items.map((item, idx) => (
                <button
                  key={`${item.url}-${idx}`}
                  type="button"
                  onClick={() => onSelectIndex(idx)}
                  aria-label={`${idx + 1}`}
                  className={cn(
                    'h-11 w-11 shrink-0 overflow-hidden rounded-lg border-2 transition',
                    idx === index
                      ? 'border-sky-400 ring-2 ring-sky-400/40'
                      : 'border-transparent opacity-60 hover:opacity-100',
                  )}
                >
                  <img
                    src={item.url}
                    alt=""
                    className="h-full w-full object-cover"
                    draggable={false}
                  />
                </button>
              ))}
            </div>
          )}
        </footer>
      )}
    </div>
  )
}
