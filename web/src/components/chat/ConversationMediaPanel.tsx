import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery } from '@tanstack/react-query'
import {
  Download,
  Eye,
  FileText,
  Film,
  Images,
  Loader2,
  Lock,
  MessageSquare,
  Play,
  RefreshCw,
  X,
} from 'lucide-react'
import { conversationsApi, type ConversationMediaItem } from '../../api/conversations'
import { useDecryptedMediaUrl } from '../../hooks/useE2eeDecryption'
import { e2eeManager } from '../../lib/e2eeManager'
import { timeAgo } from '../../lib/format'
import {
  formatDuration,
  formatFileSize,
  getFileBadge,
  triggerFileDownload,
} from '../../lib/mediaValidation'
import { useE2eeStore } from '../../stores/e2eeStore'
import { imageViewer, type ViewerImageItem } from '../../stores/imageViewerStore'
import { mediaPreview } from '../../stores/mediaPreviewStore'
import { Skeleton } from '../ui/Feedback'
import { ImageZoomBadge } from '../ui/ImageLightbox'

type MediaTab = 'Image' | 'Video' | 'File'

interface ConversationMediaPanelProps {
  conversationId: string
  onClose: () => void
  onJumpToMessage: (messageId: string) => void
}

/**
 * Panel xem lại phương tiện & tài liệu đã gửi trong hội thoại theo 3 tab: Ảnh, Video và Tài liệu.
 */
export function ConversationMediaPanel({
  conversationId,
  onClose,
  onJumpToMessage,
}: ConversationMediaPanelProps) {
  const { t } = useTranslation()
  const [activeTab, setActiveTab] = useState<MediaTab>('Image')

  const mediaQuery = useInfiniteQuery({
    queryKey: ['conversation-media', conversationId, activeTab],
    queryFn: ({ pageParam }) => conversationsApi.media(conversationId, pageParam, 24, activeTab),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => (last.hasMore && last.nextCursor ? last.nextCursor : undefined),
    enabled: Boolean(conversationId),
  })

  const items = mediaQuery.data?.pages.flatMap((page) => page.items) ?? []

  const handleJump = (messageId: string) => {
    onClose()
    onJumpToMessage(messageId)
  }

  const openImageGallery = async (clickedItem: ConversationMediaItem, fallbackUrl: string) => {
    const resolved: ViewerImageItem[] = []
    for (const item of items) {
      if (item.isEncrypted) {
        if (item.mediaId === clickedItem.mediaId && item.messageId === clickedItem.messageId) {
          resolved.push({
            url: fallbackUrl,
            senderName: item.senderDisplayName,
            createdAt: item.createdAt,
            messageId: item.messageId,
          })
          continue
        }
        const meta = e2eeManager.getCachedAttachmentMeta(item.mediaId)
        if (!meta) continue
        try {
          const url = await e2eeManager.resolveEncryptedMediaUrl(item.mediaId, item.url, meta)
          resolved.push({
            url,
            senderName: item.senderDisplayName,
            createdAt: item.createdAt,
            messageId: item.messageId,
          })
        } catch {
          // Bỏ qua ảnh chưa giải mã được.
        }
      } else {
        resolved.push({
          url: item.url,
          senderName: item.senderDisplayName,
          createdAt: item.createdAt,
          messageId: item.messageId,
        })
      }
    }

    const startIndex = resolved.findIndex((r) => r.messageId === clickedItem.messageId && r.url === fallbackUrl)
    if (resolved.length > 0) {
      imageViewer.openGallery(resolved, startIndex >= 0 ? startIndex : 0, handleJump)
      return
    }
    imageViewer.openImage(
      {
        url: fallbackUrl,
        senderName: clickedItem.senderDisplayName,
        createdAt: clickedItem.createdAt,
        messageId: clickedItem.messageId,
      },
      handleJump,
    )
  }

  const tabs: { id: MediaTab; label: string; icon: typeof Images }[] = [
    { id: 'Image', label: t('media.tab_images'), icon: Images },
    { id: 'Video', label: t('media.tab_videos'), icon: Film },
    { id: 'File', label: t('media.tab_files'), icon: FileText },
  ]

  return (
    <section
      aria-label={t('chat.shared_media')}
      className="border-b border-slate-200/80 bg-white px-4 py-3 dark:border-slate-800 dark:bg-[#121826]"
    >
      <div className="mb-2.5 flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-1 rounded-xl bg-slate-100 p-1 dark:bg-[#1A2234]">
          {tabs.map((tabItem) => {
            const Icon = tabItem.icon
            const isSelected = activeTab === tabItem.id
            return (
              <button
                key={tabItem.id}
                type="button"
                onClick={() => setActiveTab(tabItem.id)}
                className={`inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-semibold transition ${
                  isSelected
                    ? 'bg-white text-sky-600 shadow-xs dark:bg-[#121826] dark:text-sky-400'
                    : 'text-slate-600 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-100'
                }`}
              >
                <Icon className="h-3.5 w-3.5" />
                <span>{tabItem.label}</span>
              </button>
            )
          })}
        </div>

        <div className="flex items-center gap-1">
          <button
            type="button"
            onClick={() => void mediaQuery.refetch()}
            disabled={mediaQuery.isFetching}
            title={t('notifications.refresh')}
            aria-label={t('notifications.refresh')}
            className="rounded-full p-1 text-slate-500 hover:bg-slate-100 disabled:opacity-50 dark:text-slate-400 dark:hover:bg-slate-800"
          >
            <RefreshCw className={`h-3.5 w-3.5 ${mediaQuery.isFetching ? 'animate-spin' : ''}`} />
          </button>
          <button
            type="button"
            onClick={onClose}
            aria-label={t('chat.cancel')}
            className="rounded-full p-1 text-slate-500 hover:bg-slate-200 dark:hover:bg-slate-800"
          >
            <X className="h-4 w-4" />
          </button>
        </div>
      </div>

      {mediaQuery.isLoading ? (
        <div className="grid grid-cols-4 gap-2 sm:grid-cols-6">
          {[1, 2, 3, 4, 5, 6].map((idx) => (
            <Skeleton key={idx} className="aspect-square w-full rounded-xl" />
          ))}
        </div>
      ) : mediaQuery.isError ? (
        <div className="py-3 text-center text-xs text-rose-500">
          <p>{t('chat.shared_media_error')}</p>
          <button
            type="button"
            onClick={() => void mediaQuery.refetch()}
            className="mt-1 font-semibold text-sky-600 hover:underline dark:text-sky-400"
          >
            {t('common.retry')}
          </button>
        </div>
      ) : items.length === 0 ? (
        <div className="flex flex-col items-center justify-center gap-1.5 py-5 text-center text-xs text-slate-500 dark:text-slate-400">
          {activeTab === 'Video' ? (
            <Film className="h-6 w-6 opacity-40" />
          ) : activeTab === 'File' ? (
            <FileText className="h-6 w-6 opacity-40" />
          ) : (
            <Images className="h-6 w-6 opacity-40" />
          )}
          <p>
            {activeTab === 'Video'
              ? t('media.shared_videos_empty')
              : activeTab === 'File'
                ? t('media.shared_files_empty')
                : t('chat.shared_media_empty')}
          </p>
        </div>
      ) : (
        <div className="max-h-72 space-y-2.5 overflow-y-auto pr-0.5">
          {activeTab === 'Image' && (
            <div className="grid grid-cols-3 gap-2 sm:grid-cols-4 md:grid-cols-6">
              {items.map((item) => (
                <MediaImageGridItem
                  key={`${item.messageId}-${item.mediaId}`}
                  item={item}
                  onOpen={(resolvedUrl) => void openImageGallery(item, resolvedUrl)}
                  onJump={() => handleJump(item.messageId)}
                />
              ))}
            </div>
          )}

          {activeTab === 'Video' && (
            <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 md:grid-cols-4">
              {items.map((item) => (
                <MediaVideoGridItem
                  key={`${item.messageId}-${item.mediaId}`}
                  item={item}
                  onJump={() => handleJump(item.messageId)}
                />
              ))}
            </div>
          )}

          {activeTab === 'File' && (
            <ul className="space-y-1.5">
              {items.map((item) => (
                <MediaFileListItem
                  key={`${item.messageId}-${item.mediaId}`}
                  item={item}
                  onJump={() => handleJump(item.messageId)}
                />
              ))}
            </ul>
          )}

          {mediaQuery.hasNextPage && (
            <div className="text-center">
              <button
                type="button"
                onClick={() => void mediaQuery.fetchNextPage()}
                disabled={mediaQuery.isFetchingNextPage}
                className="rounded-lg px-3 py-1 text-xs font-semibold text-sky-600 hover:bg-sky-50 disabled:opacity-50 dark:text-sky-400 dark:hover:bg-sky-500/10"
              >
                {mediaQuery.isFetchingNextPage ? t('social.loading') : t('chat.load_more_media')}
              </button>
            </div>
          )}
        </div>
      )}
    </section>
  )
}

function MediaImageGridItem({
  item,
  onOpen,
  onJump,
}: {
  item: ConversationMediaItem
  onOpen: (resolvedUrl: string) => void
  onJump: () => void
}) {
  const { t } = useTranslation()
  useE2eeStore((s) => s.keyRevision)
  const isEncrypted = Boolean(item.isEncrypted)
  const meta = isEncrypted ? e2eeManager.getCachedAttachmentMeta(item.mediaId) : undefined
  const { url: resolvedUrl, loading } = useDecryptedMediaUrl(
    item.mediaId,
    item.url,
    isEncrypted,
    meta,
  )

  if (isEncrypted && !resolvedUrl) {
    return (
      <button
        type="button"
        onClick={onJump}
        title={t('lightbox.jump_to_message')}
        className="flex aspect-square flex-col items-center justify-center gap-1 rounded-xl border border-slate-200/80 bg-slate-100 p-2 text-center text-[10px] text-slate-500 hover:bg-slate-200 dark:border-slate-700/80 dark:bg-slate-900 dark:text-slate-400"
      >
        {loading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Lock className="h-4 w-4" />}
        <span className="line-clamp-2">
          {loading ? t('e2ee.decrypting_media') : t('lightbox.jump_to_message')}
        </span>
      </button>
    )
  }

  const finalUrl = resolvedUrl ?? item.url
  const thumbUrl = isEncrypted ? finalUrl : (item.thumbnailUrl ?? finalUrl)

  return (
    <div className="group relative aspect-square overflow-hidden rounded-xl border border-slate-200/80 bg-slate-100 dark:border-slate-700/80 dark:bg-slate-900">
      <button
        type="button"
        onClick={() => onOpen(finalUrl)}
        aria-label={item.senderDisplayName}
        className="h-full w-full cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-sky-500"
      >
        <img
          src={thumbUrl}
          alt=""
          loading="lazy"
          className="h-full w-full object-cover transition duration-200 group-hover:scale-105"
        />
        <ImageZoomBadge position="compact-top-right" size="xs" />
      </button>
      <button
        type="button"
        onClick={(event) => {
          event.stopPropagation()
          onJump()
        }}
        title={t('lightbox.jump_to_message')}
        aria-label={t('lightbox.jump_to_message')}
        className="absolute bottom-1.5 right-1.5 flex h-6 w-6 items-center justify-center rounded-full bg-black/60 text-white opacity-0 backdrop-blur-xs transition group-hover:opacity-100 hover:bg-sky-600 focus:opacity-100"
      >
        <MessageSquare className="h-3 w-3" />
      </button>
    </div>
  )
}

function MediaVideoGridItem({
  item,
  onJump,
}: {
  item: ConversationMediaItem
  onJump: () => void
}) {
  const { t } = useTranslation()
  useE2eeStore((s) => s.keyRevision)
  const isEncrypted = Boolean(item.isEncrypted)
  const meta = isEncrypted ? e2eeManager.getCachedAttachmentMeta(item.mediaId) : undefined
  const { url: resolvedUrl, loading } = useDecryptedMediaUrl(
    item.mediaId,
    item.url,
    isEncrypted,
    meta,
  )

  const duration = formatDuration(item.durationSeconds)
  const displayName = meta?.name || item.originalFilename || t('media.video')

  if (isEncrypted && !resolvedUrl) {
    return (
      <button
        type="button"
        onClick={onJump}
        className="flex aspect-video w-full flex-col items-center justify-center gap-1 rounded-xl border border-slate-200/80 bg-slate-900 p-2 text-[11px] text-slate-300 hover:bg-slate-800 dark:border-slate-700/80"
      >
        {loading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Lock className="h-4 w-4" />}
        <span>{loading ? t('e2ee.decrypting_media') : t('lightbox.jump_to_message')}</span>
      </button>
    )
  }

  const finalUrl = resolvedUrl ?? item.url

  return (
    <div className="group relative overflow-hidden rounded-xl border border-slate-200/80 bg-slate-950 dark:border-slate-700/80">
      <button
        type="button"
        onClick={() =>
          mediaPreview.openPreview({
            kind: 'Video',
            url: finalUrl,
            filename: displayName,
            mimeType: meta?.mimeType || item.mimeType,
            sizeBytes: meta?.size || item.sizeBytes,
            durationSeconds: item.durationSeconds,
            width: item.width,
            height: item.height,
            senderName: item.senderDisplayName,
            createdAt: item.createdAt,
          })
        }
        aria-label={displayName}
        className="relative block aspect-video w-full cursor-pointer"
      >
        {!isEncrypted && item.thumbnailUrl ? (
          <img
            src={item.thumbnailUrl}
            alt=""
            loading="lazy"
            className="h-full w-full object-cover opacity-85"
          />
        ) : (
          <video
            src={finalUrl}
            muted
            preload="metadata"
            className="h-full w-full object-cover opacity-85"
          />
        )}
        <span className="pointer-events-none absolute inset-0 flex items-center justify-center bg-black/20">
          <span className="flex h-9 w-9 items-center justify-center rounded-full bg-black/70 text-white">
            <Play className="ml-0.5 h-4 w-4 fill-current" />
          </span>
        </span>
        {duration && (
          <span className="pointer-events-none absolute bottom-1.5 left-1.5 rounded bg-black/75 px-1.5 py-0.5 text-[10px] font-semibold text-white">
            {duration}
          </span>
        )}
      </button>
      <div className="absolute right-1.5 top-1.5 flex items-center gap-1 opacity-0 transition group-hover:opacity-100">
        <button
          type="button"
          onClick={() => void triggerFileDownload(finalUrl, displayName)}
          title={t('media.download')}
          aria-label={t('media.download')}
          className="flex h-6 w-6 items-center justify-center rounded-full bg-black/65 text-white hover:bg-sky-600"
        >
          <Download className="h-3 w-3" />
        </button>
        <button
          type="button"
          onClick={onJump}
          title={t('lightbox.jump_to_message')}
          aria-label={t('lightbox.jump_to_message')}
          className="flex h-6 w-6 items-center justify-center rounded-full bg-black/65 text-white hover:bg-sky-600"
        >
          <MessageSquare className="h-3 w-3" />
        </button>
      </div>
    </div>
  )
}

function MediaFileListItem({
  item,
  onJump,
}: {
  item: ConversationMediaItem
  onJump: () => void
}) {
  const { t, i18n } = useTranslation()
  useE2eeStore((s) => s.keyRevision)
  const isEncrypted = Boolean(item.isEncrypted)
  const meta = isEncrypted ? e2eeManager.getCachedAttachmentMeta(item.mediaId) : undefined
  const { url: resolvedUrl, loading } = useDecryptedMediaUrl(
    item.mediaId,
    item.url,
    isEncrypted,
    meta,
  )

  const displayName = meta?.name || item.originalFilename || t('media.document')
  const displayMime = meta?.mimeType || item.mimeType
  const displaySize = meta?.size || item.sizeBytes
  const badge = getFileBadge(displayName, displayMime)
  const sizeLabel = displaySize ? formatFileSize(displaySize) : ''

  if (isEncrypted && !resolvedUrl) {
    return (
      <li className="flex items-center justify-between gap-2.5 rounded-xl border border-slate-200/80 bg-slate-50/70 px-3 py-2 dark:border-slate-800 dark:bg-[#1A2234]/70">
        <div className="flex items-center gap-2 text-xs text-slate-500 dark:text-slate-400">
          {loading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Lock className="h-4 w-4" />}
          <span>{loading ? t('e2ee.decrypting_media') : t('e2ee.cannot_decrypt_media')}</span>
        </div>
        <button
          type="button"
          onClick={onJump}
          className="rounded-lg px-2 py-1 text-xs font-medium text-sky-600 hover:bg-sky-50 dark:text-sky-400 dark:hover:bg-sky-500/10"
        >
          {t('lightbox.jump_to_message')}
        </button>
      </li>
    )
  }

  const finalUrl = resolvedUrl ?? item.url

  return (
    <li className="flex items-center gap-2.5 rounded-xl border border-slate-200/80 bg-slate-50/70 px-3 py-2 dark:border-slate-800 dark:bg-[#1A2234]/70">
      <span
        className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-lg text-[11px] font-extrabold ${badge.badgeClass}`}
      >
        {badge.label}
      </span>
      <div className="min-w-0 flex-1">
        <p className="truncate text-xs font-semibold text-slate-800 dark:text-slate-100">
          {displayName}
        </p>
        <p className="truncate text-[11px] text-slate-500 dark:text-slate-400">
          {[item.senderDisplayName, sizeLabel, timeAgo(item.createdAt, i18n.language)]
            .filter(Boolean)
            .join(' · ')}
        </p>
      </div>
      <div className="flex shrink-0 items-center gap-1">
        <button
          type="button"
          onClick={() =>
            mediaPreview.openPreview({
              kind: 'File',
              url: finalUrl,
              filename: displayName,
              mimeType: displayMime,
              sizeBytes: displaySize,
              senderName: item.senderDisplayName,
              createdAt: item.createdAt,
            })
          }
          title={t('media.preview')}
          aria-label={t('media.preview')}
          className="rounded-lg p-1.5 text-slate-500 hover:bg-white hover:text-sky-600 dark:text-slate-300 dark:hover:bg-slate-800"
        >
          <Eye className="h-3.5 w-3.5" />
        </button>
        <button
          type="button"
          onClick={() => void triggerFileDownload(finalUrl, displayName)}
          title={t('media.download')}
          aria-label={t('media.download')}
          className="rounded-lg p-1.5 text-slate-500 hover:bg-white hover:text-sky-600 dark:text-slate-300 dark:hover:bg-slate-800"
        >
          <Download className="h-3.5 w-3.5" />
        </button>
        <button
          type="button"
          onClick={onJump}
          title={t('lightbox.jump_to_message')}
          aria-label={t('lightbox.jump_to_message')}
          className="rounded-lg p-1.5 text-slate-500 hover:bg-white hover:text-sky-600 dark:text-slate-300 dark:hover:bg-slate-800"
        >
          <MessageSquare className="h-3.5 w-3.5" />
        </button>
      </div>
    </li>
  )
}
