import { useEffect } from 'react'
import { createPortal } from 'react-dom'
import { useTranslation } from 'react-i18next'
import { Download, ExternalLink, FileText, X } from 'lucide-react'
import { timeAgo } from '../../lib/format'
import {
  formatDuration,
  formatFileSize,
  getFileBadge,
  isPdfFile,
  triggerFileDownload,
} from '../../lib/mediaValidation'
import { useMediaPreviewStore } from '../../stores/mediaPreviewStore'

/**
 * Modal xem trước Video (trình phát HTML5 `<video controls>` sạch sẽ) và Tài liệu (xem PDF trực tiếp
 * hoặc thông tin tệp + nút tải xuống).
 */
export function MediaPreviewModal() {
  const { t, i18n } = useTranslation()
  const item = useMediaPreviewStore((state) => state.item)
  const close = useMediaPreviewStore((state) => state.close)

  useEffect(() => {
    if (!item) {
      return
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        close()
      }
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [item, close])

  if (!item) {
    return null
  }

  const displayName = item.filename?.trim() || (item.kind === 'Video' ? t('media.video') : t('media.document'))
  const durationLabel = item.kind === 'Video' ? formatDuration(item.durationSeconds) : null
  const sizeLabel = item.sizeBytes && item.sizeBytes > 0 ? formatFileSize(item.sizeBytes) : null
  const resolutionLabel =
    item.kind === 'Video' && item.width && item.height ? `${item.width}×${item.height}` : null

  const metaParts = [
    durationLabel,
    sizeLabel,
    resolutionLabel,
    item.senderName,
    item.createdAt ? timeAgo(item.createdAt, i18n.language) : null,
  ].filter(Boolean)

  const badge = getFileBadge(displayName, item.mimeType)
  const pdf = item.kind === 'File' && isPdfFile(displayName, item.mimeType)

  return createPortal(
    <div
      role="dialog"
      aria-modal="true"
      aria-label={displayName}
      onClick={close}
      className="fixed inset-0 z-[120] flex items-center justify-center bg-slate-950/85 p-3 backdrop-blur-xs sm:p-6"
    >
      <div
        onClick={(event) => event.stopPropagation()}
        className="flex max-h-[92vh] w-full max-w-4xl flex-col overflow-hidden rounded-2xl border border-slate-700/80 bg-[#0F172A] text-slate-100 shadow-2xl"
      >
        <header className="flex items-center justify-between gap-3 border-b border-slate-800 px-4 py-3">
          <div className="min-w-0 flex-1">
            <h2 className="truncate text-sm font-bold text-white">{displayName}</h2>
            {metaParts.length > 0 && (
              <p className="truncate text-xs text-slate-400">{metaParts.join(' · ')}</p>
            )}
          </div>

          <div className="flex shrink-0 items-center gap-2">
            <button
              type="button"
              onClick={() => void triggerFileDownload(item.url, displayName)}
              className="inline-flex items-center gap-1.5 rounded-xl bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white transition hover:bg-sky-500"
            >
              <Download className="h-3.5 w-3.5" />
              <span>{t('media.download')}</span>
            </button>
            <button
              type="button"
              onClick={close}
              aria-label={t('lightbox.close')}
              className="rounded-xl bg-slate-800 p-1.5 text-slate-300 transition hover:bg-slate-700 hover:text-white"
            >
              <X className="h-4 w-4" />
            </button>
          </div>
        </header>

        <div className="flex min-h-0 flex-1 items-center justify-center overflow-auto bg-[#090D16] p-3 sm:p-5">
          {item.kind === 'Video' ? (
            <video
              key={item.url}
              src={item.url}
              controls
              playsInline
              className="max-h-[76vh] w-full rounded-xl bg-black outline-none"
            />
          ) : pdf ? (
            <div className="flex h-[74vh] w-full flex-col gap-2">
              <iframe
                key={item.url}
                src={item.url}
                title={displayName}
                className="h-full w-full rounded-xl border border-slate-800 bg-white"
              />
              <div className="flex items-center justify-end">
                <a
                  href={item.url}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="inline-flex items-center gap-1 text-xs font-medium text-sky-400 hover:underline"
                >
                  <ExternalLink className="h-3.5 w-3.5" />
                  <span>{t('media.open_in_new_tab')}</span>
                </a>
              </div>
            </div>
          ) : (
            <div className="flex max-w-md flex-col items-center gap-4 rounded-2xl border border-slate-800 bg-[#121826] p-8 text-center">
              <div className="flex items-center gap-3">
                <span className={`rounded-xl px-3 py-2 text-sm font-extrabold ${badge.badgeClass}`}>
                  {badge.label}
                </span>
                <FileText className="h-8 w-8 text-slate-400" />
              </div>
              <div className="space-y-1">
                <p className="break-all text-sm font-bold text-white">{displayName}</p>
                {sizeLabel && <p className="text-xs text-slate-400">{sizeLabel}</p>}
              </div>
              <p className="text-xs text-slate-400">{t('media.preview_not_available')}</p>
              <button
                type="button"
                onClick={() => void triggerFileDownload(item.url, displayName)}
                className="inline-flex items-center gap-2 rounded-xl bg-sky-600 px-4 py-2 text-xs font-semibold text-white transition hover:bg-sky-500"
              >
                <Download className="h-4 w-4" />
                <span>{t('media.download_file')}</span>
              </button>
            </div>
          )}
        </div>
      </div>
    </div>,
    document.body,
  )
}
