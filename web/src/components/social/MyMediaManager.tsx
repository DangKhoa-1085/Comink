import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Download, Eye, Film, FolderOpen, HardDrive, Play, Search, Trash2 } from 'lucide-react'
import { mediaApi } from '../../api/media'
import type { MediaResourceType, MyMediaItem } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { timeAgo } from '../../lib/format'
import {
  formatDuration,
  formatFileSize,
  getFileBadge,
  MAX_USER_STORAGE_BYTES,
  triggerFileDownload,
} from '../../lib/mediaValidation'
import { imageViewer } from '../../stores/imageViewerStore'
import { mediaPreview } from '../../stores/mediaPreviewStore'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Alert, Card, Spinner } from '../ui/Feedback'

type TypeFilter = 'All' | MediaResourceType

/** Quản lý kho tệp đã gửi của người dùng kèm thanh hạn mức dung lượng (tối đa 2 GB). */
export function MyMediaManager() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [typeFilter, setTypeFilter] = useState<TypeFilter>('All')
  const [contextFilter, setContextFilter] = useState<string>('All')
  const [searchInput, setSearchInput] = useState('')

  const usageQuery = useQuery({
    queryKey: ['my-media-usage'],
    queryFn: mediaApi.getUsage,
  })

  const listQuery = useInfiniteQuery({
    queryKey: ['my-media', typeFilter, contextFilter, searchInput.trim()],
    queryFn: ({ pageParam }) =>
      mediaApi.listMine({
        type: typeFilter,
        context: contextFilter,
        search: searchInput.trim(),
        cursor: pageParam,
        limit: 24,
      }),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => (last.hasMore && last.nextCursor ? last.nextCursor : undefined),
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => mediaApi.remove(id),
    onSuccess: () => {
      toast.success(t('media.deleted'))
      void queryClient.invalidateQueries({ queryKey: ['my-media'] })
      void queryClient.invalidateQueries({ queryKey: ['my-media-usage'] })
      void queryClient.invalidateQueries({ queryKey: ['albums'] })
      void queryClient.invalidateQueries({ queryKey: ['album-detail'] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const usage = usageQuery.data
  const maxBytes = usage?.maxBytes || MAX_USER_STORAGE_BYTES
  const totalBytes = usage?.totalBytes ?? 0
  const imagePct = Math.min(100, ((usage?.imageBytes ?? 0) / maxBytes) * 100)
  const videoPct = Math.min(100 - imagePct, ((usage?.videoBytes ?? 0) / maxBytes) * 100)
  const filePct = Math.min(100 - imagePct - videoPct, ((usage?.fileBytes ?? 0) / maxBytes) * 100)

  const items = listQuery.data?.pages.flatMap((page) => page.items) ?? []

  const openItemPreview = (item: MyMediaItem) => {
    if (item.resourceType === 'Image') {
      imageViewer.openImage({
        url: item.url,
        caption: item.originalFilename ?? t('media.image'),
        createdAt: item.createdAt,
      })
      return
    }
    mediaPreview.openPreview({
      kind: item.resourceType === 'Video' ? 'Video' : 'File',
      url: item.url,
      filename: item.originalFilename,
      mimeType: item.mimeType,
      sizeBytes: item.sizeBytes,
      durationSeconds: item.durationSeconds,
      width: item.width,
      height: item.height,
      createdAt: item.createdAt,
    })
  }

  const typeButtons: { id: TypeFilter; label: string }[] = [
    { id: 'All', label: t('media.filter_all') },
    { id: 'Image', label: t('media.tab_images') },
    { id: 'Video', label: t('media.tab_videos') },
    { id: 'File', label: t('media.tab_files') },
  ]

  return (
    <div className="space-y-4">
      <Card className="space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <HardDrive className="h-4 w-4 text-sky-600 dark:text-sky-400" />
            <h2 className="text-sm font-bold text-slate-900 dark:text-slate-100">
              {t('media.quota_title')}
            </h2>
          </div>
          <p className="text-xs font-semibold text-slate-600 dark:text-slate-300">
            {formatFileSize(totalBytes)} / {formatFileSize(maxBytes)}
          </p>
        </div>

        <div className="flex h-2.5 w-full overflow-hidden rounded-full bg-slate-100 dark:bg-slate-800">
          <div style={{ width: `${imagePct}%` }} className="bg-sky-500 transition-all" />
          <div style={{ width: `${videoPct}%` }} className="bg-violet-500 transition-all" />
          <div style={{ width: `${filePct}%` }} className="bg-amber-500 transition-all" />
        </div>

        <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-slate-500 dark:text-slate-400">
          <span className="flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-full bg-sky-500" />
            {t('media.tab_images')}: {formatFileSize(usage?.imageBytes ?? 0)}
          </span>
          <span className="flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-full bg-violet-500" />
            {t('media.tab_videos')}: {formatFileSize(usage?.videoBytes ?? 0)}
          </span>
          <span className="flex items-center gap-1.5">
            <span className="h-2 w-2 rounded-full bg-amber-500" />
            {t('media.tab_files')}: {formatFileSize(usage?.fileBytes ?? 0)}
          </span>
          <span className="ml-auto font-medium">
            {t('media.total_files', { count: usage?.totalCount ?? 0 })}
          </span>
        </div>
      </Card>

      <Card className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-1 rounded-xl bg-slate-100 p-1 dark:bg-[#1A2234]">
            {typeButtons.map((btn) => (
              <button
                key={btn.id}
                type="button"
                onClick={() => setTypeFilter(btn.id)}
                className={`rounded-lg px-2.5 py-1 text-xs font-semibold transition ${
                  typeFilter === btn.id
                    ? 'bg-white text-sky-600 shadow-xs dark:bg-[#121826] dark:text-sky-400'
                    : 'text-slate-600 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-100'
                }`}
              >
                {btn.label}
              </button>
            ))}
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <select
              value={contextFilter}
              onChange={(event) => setContextFilter(event.target.value)}
              aria-label={t('media.context_filter')}
              className="h-8 rounded-xl border border-slate-200 bg-slate-50 px-2.5 text-xs font-semibold outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200"
            >
              <option value="All">{t('media.context_all')}</option>
              <option value="Message">{t('media.context_message')}</option>
              <option value="Post">{t('media.context_post')}</option>
              <option value="Album">{t('media.context_album')}</option>
              <option value="Locket">{t('media.context_locket')}</option>
            </select>

            <div className="relative">
              <Search className="pointer-events-none absolute left-2.5 top-2 h-4 w-4 text-slate-400" />
              <input
                value={searchInput}
                onChange={(event) => setSearchInput(event.target.value)}
                placeholder={t('media.search_placeholder')}
                className="h-8 w-44 rounded-xl border border-slate-200 bg-slate-50 pl-8 pr-3 text-xs outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
              />
            </div>
          </div>
        </div>

        {listQuery.isLoading ? (
          <div className="flex items-center justify-center gap-2 py-10 text-sm text-slate-500">
            <Spinner className="text-sky-600 dark:text-sky-400" />
            <span>{t('social.loading')}</span>
          </div>
        ) : listQuery.isError ? (
          <Alert variant="error">
            <p className="mb-2">{t('media.load_error')}</p>
            <Button variant="outline" size="sm" onClick={() => void listQuery.refetch()}>
              {t('common.retry')}
            </Button>
          </Alert>
        ) : items.length === 0 ? (
          <div className="flex flex-col items-center justify-center gap-2 rounded-2xl border border-dashed border-slate-300 py-10 text-center text-xs text-slate-500 dark:border-slate-700 dark:text-slate-400">
            <FolderOpen className="h-8 w-8 opacity-40" />
            <p>{t('media.manager_empty')}</p>
          </div>
        ) : (
          <div className="space-y-2">
            <ul className="divide-y divide-slate-100 dark:divide-slate-800">
              {items.map((item) => {
                const displayName = item.originalFilename || t(`media.${item.resourceType.toLowerCase()}`)
                const badge = getFileBadge(displayName, item.mimeType)
                const duration = formatDuration(item.durationSeconds)
                return (
                  <li key={item.id} className="flex items-center gap-3 py-2.5">
                    {item.resourceType === 'Image' ? (
                      <button
                        type="button"
                        onClick={() => openItemPreview(item)}
                        className="h-11 w-11 shrink-0 overflow-hidden rounded-xl bg-slate-100 dark:bg-slate-800"
                      >
                        <img
                          src={item.thumbnailUrl ?? item.url}
                          alt=""
                          loading="lazy"
                          className="h-full w-full object-cover"
                        />
                      </button>
                    ) : item.resourceType === 'Video' ? (
                      <button
                        type="button"
                        onClick={() => openItemPreview(item)}
                        className="relative flex h-11 w-11 shrink-0 items-center justify-center overflow-hidden rounded-xl bg-slate-900 text-white"
                      >
                        {item.thumbnailUrl ? (
                          <img
                            src={item.thumbnailUrl}
                            alt=""
                            loading="lazy"
                            className="h-full w-full object-cover opacity-75"
                          />
                        ) : (
                          <Film className="h-5 w-5 opacity-75" />
                        )}
                        <Play className="absolute h-4 w-4 fill-current drop-shadow" />
                      </button>
                    ) : (
                      <button
                        type="button"
                        onClick={() => openItemPreview(item)}
                        className={`flex h-11 w-11 shrink-0 items-center justify-center rounded-xl text-[11px] font-extrabold ${badge.badgeClass}`}
                      >
                        {badge.label}
                      </button>
                    )}

                    <div className="min-w-0 flex-1">
                      <p className="truncate text-xs font-semibold text-slate-800 dark:text-slate-100">
                        {displayName}
                      </p>
                      <p className="truncate text-[11px] text-slate-500 dark:text-slate-400">
                        {[
                          t(`media.context_${item.context.toLowerCase()}`, { defaultValue: item.context }),
                          formatFileSize(item.sizeBytes),
                          duration,
                          timeAgo(item.createdAt, i18n.language),
                        ]
                          .filter(Boolean)
                          .join(' · ')}
                      </p>
                    </div>

                    <div className="flex shrink-0 items-center gap-1">
                      <button
                        type="button"
                        onClick={() => openItemPreview(item)}
                        title={t('media.preview')}
                        aria-label={t('media.preview')}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 hover:text-sky-600 dark:text-slate-400 dark:hover:bg-slate-800"
                      >
                        <Eye className="h-4 w-4" />
                      </button>
                      <button
                        type="button"
                        onClick={() => void triggerFileDownload(item.url, displayName)}
                        title={t('media.download')}
                        aria-label={t('media.download')}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 hover:text-sky-600 dark:text-slate-400 dark:hover:bg-slate-800"
                      >
                        <Download className="h-4 w-4" />
                      </button>
                      <button
                        type="button"
                        disabled={deleteMutation.isPending}
                        onClick={() => {
                          if (window.confirm(t('media.confirm_delete'))) {
                            deleteMutation.mutate(item.id)
                          }
                        }}
                        title={t('media.delete')}
                        aria-label={t('media.delete')}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-600 disabled:opacity-50 dark:text-slate-400 dark:hover:bg-rose-500/15"
                      >
                        <Trash2 className="h-4 w-4" />
                      </button>
                    </div>
                  </li>
                )
              })}
            </ul>

            {listQuery.hasNextPage && (
              <div className="pt-2 text-center">
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => void listQuery.fetchNextPage()}
                  disabled={listQuery.isFetchingNextPage}
                >
                  {listQuery.isFetchingNextPage ? t('social.loading') : t('social.load_more')}
                </Button>
              </div>
            )}
          </div>
        )}
      </Card>
    </div>
  )
}
