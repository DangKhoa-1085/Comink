import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  ArrowLeft,
  BookmarkCheck,
  Download,
  FolderPlus,
  Globe2,
  Images,
  Loader2,
  Lock,
  Pencil,
  Play,
  Plus,
  Trash2,
  Users,
  X,
} from 'lucide-react'
import { albumsApi } from '../../api/albums'
import { mediaApi } from '../../api/media'
import type { AlbumSummary, Visibility } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import {
  ACCEPT_IMAGE,
  ACCEPT_VIDEO,
  formatDuration,
  formatFileSize,
  triggerFileDownload,
  validateMediaFile,
} from '../../lib/mediaValidation'
import { imageViewer } from '../../stores/imageViewerStore'
import { mediaPreview } from '../../stores/mediaPreviewStore'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Alert, Card, Spinner } from '../ui/Feedback'
import { ImageZoomBadge } from '../ui/ImageLightbox'

interface AlbumsSectionProps {
  userId: string
  isOwner: boolean
}

const VISIBILITY_ICON = {
  Public: Globe2,
  Friends: Users,
  OnlyMe: Lock,
} as const

/** Quản lý và xem Album ảnh/video trên trang hồ sơ (cá nhân & bạn bè). */
export function AlbumsSection({ userId, isOwner }: AlbumsSectionProps) {
  const { t } = useTranslation()
  const queryClient = useQueryClient()
  const [selectedAlbumId, setSelectedAlbumId] = useState<string | null>(null)
  const [modalMode, setModalMode] = useState<'create' | AlbumSummary | null>(null)
  const [uploading, setUploading] = useState(false)
  const mediaInputRef = useRef<HTMLInputElement | null>(null)

  const albumsQuery = useQuery({
    queryKey: ['albums', userId],
    queryFn: () => albumsApi.listByUser(userId),
    enabled: Boolean(userId),
  })

  const detailQuery = useQuery({
    queryKey: ['album-detail', selectedAlbumId],
    queryFn: () => albumsApi.getById(selectedAlbumId!),
    enabled: Boolean(selectedAlbumId),
  })

  const deleteAlbumMutation = useMutation({
    mutationFn: (albumId: string) => albumsApi.remove(albumId),
    onSuccess: () => {
      toast.success(t('albums.deleted'))
      setSelectedAlbumId(null)
      void queryClient.invalidateQueries({ queryKey: ['albums', userId] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const setCoverMutation = useMutation({
    mutationFn: (payload: { albumId: string; mediaId: string }) =>
      albumsApi.update(payload.albumId, { coverMediaId: payload.mediaId }),
    onSuccess: () => {
      toast.success(t('albums.cover_updated'))
      void queryClient.invalidateQueries({ queryKey: ['albums', userId] })
      void queryClient.invalidateQueries({ queryKey: ['album-detail', selectedAlbumId] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const removeItemMutation = useMutation({
    mutationFn: (payload: { albumId: string; mediaId: string }) =>
      albumsApi.removeItem(payload.albumId, payload.mediaId),
    onSuccess: () => {
      toast.success(t('albums.item_removed'))
      void queryClient.invalidateQueries({ queryKey: ['albums', userId] })
      void queryClient.invalidateQueries({ queryKey: ['album-detail', selectedAlbumId] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const handleUploadAlbumItems = async (files: FileList | null) => {
    if (!files || files.length === 0 || !selectedAlbumId || uploading) {
      return
    }

    const picked = Array.from(files).slice(0, 20)
    setUploading(true)
    const registeredIds: string[] = []

    try {
      for (const file of picked) {
        const validation = validateMediaFile(file, ['Image', 'Video'])
        if (!validation.ok) {
          toast.error(t(validation.errorKey))
          continue
        }

        const signature = await mediaApi.getSignature('Album', validation.kind)
        const uploaded = await mediaApi.upload(signature, file)
        const asset = await mediaApi.register({
          providerPublicId: uploaded.providerPublicId,
          url: uploaded.url,
          thumbnailUrl: uploaded.thumbnailUrl ?? (validation.kind === 'Image' ? uploaded.url : null),
          mimeType: uploaded.mimeType,
          sizeBytes: uploaded.sizeBytes,
          width: uploaded.width ?? null,
          height: uploaded.height ?? null,
          context: 'Album',
          originalFilename: uploaded.originalFilename ?? file.name,
          durationSeconds: uploaded.durationSeconds ?? null,
        })
        registeredIds.push(asset.id)
      }

      if (registeredIds.length > 0) {
        await albumsApi.addItems(selectedAlbumId, registeredIds)
        toast.success(t('albums.items_added', { count: registeredIds.length }))
        void queryClient.invalidateQueries({ queryKey: ['albums', userId] })
        void queryClient.invalidateQueries({ queryKey: ['album-detail', selectedAlbumId] })
        void queryClient.invalidateQueries({ queryKey: ['my-media'] })
        void queryClient.invalidateQueries({ queryKey: ['my-media-usage'] })
      }
    } catch (error) {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    } finally {
      setUploading(false)
      if (mediaInputRef.current) {
        mediaInputRef.current.value = ''
      }
    }
  }

  if (selectedAlbumId) {
    if (detailQuery.isLoading) {
      return (
        <Card className="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
          <Spinner className="text-sky-600 dark:text-sky-400" />
          <span>{t('social.loading')}</span>
        </Card>
      )
    }

    if (detailQuery.isError || !detailQuery.data) {
      return (
        <Card>
          <Button variant="ghost" size="sm" onClick={() => setSelectedAlbumId(null)} className="mb-3">
            <ArrowLeft className="h-4 w-4" />
            <span>{t('albums.back')}</span>
          </Button>
          <Alert variant="error">
            <p className="mb-2">{t('albums.load_error')}</p>
            <Button variant="outline" size="sm" onClick={() => void detailQuery.refetch()}>
              {t('common.retry')}
            </Button>
          </Alert>
        </Card>
      )
    }

    const album = detailQuery.data
    const VisIcon = VISIBILITY_ICON[album.visibility]
    const imageItems = album.items.filter((i) => i.resourceType !== 'Video' && i.resourceType !== 'File')
    const galleryItems = imageItems.map((i) => ({
      url: i.url,
      caption: i.originalFilename ?? album.title,
      createdAt: i.addedAt,
    }))

    return (
      <Card className="space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0 flex-1">
            <button
              type="button"
              onClick={() => setSelectedAlbumId(null)}
              className="mb-1.5 inline-flex items-center gap-1 text-xs font-semibold text-sky-600 hover:underline dark:text-sky-400"
            >
              <ArrowLeft className="h-3.5 w-3.5" />
              <span>{t('albums.back')}</span>
            </button>
            <h2 className="flex items-center gap-2 text-base font-bold text-slate-900 dark:text-slate-100">
              <span className="truncate">{album.title}</span>
              <VisIcon
                className="h-3.5 w-3.5 shrink-0 text-slate-400"
                aria-label={t(`social.visibility_${album.visibility.toLowerCase()}`)}
              />
            </h2>
            {album.description && (
              <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">{album.description}</p>
            )}
          </div>

          {isOwner && album.isMine && (
            <div className="flex flex-wrap items-center gap-1.5">
              <input
                ref={mediaInputRef}
                type="file"
                accept={`${ACCEPT_IMAGE},${ACCEPT_VIDEO}`}
                multiple
                hidden
                onChange={(event) => void handleUploadAlbumItems(event.target.files)}
              />
              <Button
                size="sm"
                onClick={() => mediaInputRef.current?.click()}
                disabled={uploading}
              >
                {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Plus className="h-4 w-4" />}
                <span>{t('albums.add_media')}</span>
              </Button>
              <Button
                variant="outline"
                size="sm"
                onClick={() =>
                  setModalMode({
                    id: album.id,
                    ownerId: album.ownerId,
                    title: album.title,
                    description: album.description,
                    visibility: album.visibility,
                    coverMediaId: album.coverMediaId,
                    coverUrl: album.coverUrl,
                    itemCount: album.items.length,
                    isMine: album.isMine,
                    createdAt: album.createdAt,
                    updatedAt: album.updatedAt,
                  })
                }
                title={t('albums.edit')}
                aria-label={t('albums.edit')}
              >
                <Pencil className="h-3.5 w-3.5" />
              </Button>
              <Button
                variant="danger"
                size="sm"
                disabled={deleteAlbumMutation.isPending}
                onClick={() => {
                  if (window.confirm(t('albums.confirm_delete'))) {
                    deleteAlbumMutation.mutate(album.id)
                  }
                }}
                title={t('albums.delete')}
                aria-label={t('albums.delete')}
              >
                <Trash2 className="h-3.5 w-3.5" />
              </Button>
            </div>
          )}
        </div>

        {album.items.length === 0 ? (
          <div className="flex flex-col items-center justify-center gap-2 rounded-2xl border border-dashed border-slate-300 py-10 text-center text-xs text-slate-500 dark:border-slate-700 dark:text-slate-400">
            <Images className="h-8 w-8 opacity-40" />
            <p>{t('albums.empty_items')}</p>
          </div>
        ) : (
          <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 md:grid-cols-4">
            {album.items.map((item) => {
              const isVideo = item.resourceType === 'Video'
              const isCover = album.coverMediaId === item.mediaId
              const imageIdx = imageItems.findIndex((i) => i.mediaId === item.mediaId)

              return (
                <div
                  key={item.mediaId}
                  className="group relative aspect-square overflow-hidden rounded-xl border border-slate-200/80 bg-slate-900 dark:border-slate-700/80"
                >
                  {isVideo ? (
                    <button
                      type="button"
                      onClick={() =>
                        mediaPreview.openPreview({
                          kind: 'Video',
                          url: item.url,
                          filename: item.originalFilename,
                          mimeType: item.mimeType,
                          sizeBytes: item.sizeBytes,
                          durationSeconds: item.durationSeconds,
                          width: item.width,
                          height: item.height,
                          createdAt: item.addedAt,
                        })
                      }
                      aria-label={t('media.play_video')}
                      className="relative h-full w-full cursor-pointer"
                    >
                      {item.thumbnailUrl ? (
                        <img
                          src={item.thumbnailUrl}
                          alt=""
                          loading="lazy"
                          className="h-full w-full object-cover opacity-85"
                        />
                      ) : (
                        <video
                          src={item.url}
                          muted
                          preload="metadata"
                          className="h-full w-full object-cover opacity-85"
                        />
                      )}
                      <span className="pointer-events-none absolute inset-0 flex items-center justify-center bg-black/20">
                        <span className="flex h-9 w-9 items-center justify-center rounded-full bg-black/65 text-white">
                          <Play className="ml-0.5 h-4 w-4 fill-current" />
                        </span>
                      </span>
                      <span className="pointer-events-none absolute bottom-1.5 left-1.5 rounded bg-black/70 px-1.5 py-0.5 text-[10px] font-semibold text-white">
                        {formatDuration(item.durationSeconds) ?? formatFileSize(item.sizeBytes)}
                      </span>
                    </button>
                  ) : (
                    <button
                      type="button"
                      onClick={() => imageViewer.openGallery(galleryItems, Math.max(imageIdx, 0))}
                      aria-label={t('lightbox.open_image')}
                      className="h-full w-full cursor-pointer"
                    >
                      <img
                        src={item.thumbnailUrl ?? item.url}
                        alt=""
                        loading="lazy"
                        className="h-full w-full object-cover transition duration-200 group-hover:scale-105"
                      />
                      <ImageZoomBadge position="compact-top-right" size="xs" />
                    </button>
                  )}

                  <div className="absolute bottom-1.5 right-1.5 flex items-center gap-1 opacity-0 transition group-hover:opacity-100">
                    <button
                      type="button"
                      onClick={() => void triggerFileDownload(item.url, item.originalFilename)}
                      title={t('media.download')}
                      aria-label={t('media.download')}
                      className="flex h-6 w-6 items-center justify-center rounded-full bg-black/65 text-white hover:bg-sky-600"
                    >
                      <Download className="h-3 w-3" />
                    </button>
                    {isOwner && album.isMine && (
                      <>
                        {!isCover && (
                          <button
                            type="button"
                            onClick={() =>
                              setCoverMutation.mutate({ albumId: album.id, mediaId: item.mediaId })
                            }
                            title={t('albums.set_cover')}
                            aria-label={t('albums.set_cover')}
                            className="flex h-6 w-6 items-center justify-center rounded-full bg-black/65 text-white hover:bg-emerald-600"
                          >
                            <BookmarkCheck className="h-3 w-3" />
                          </button>
                        )}
                        <button
                          type="button"
                          onClick={() =>
                            removeItemMutation.mutate({ albumId: album.id, mediaId: item.mediaId })
                          }
                          title={t('albums.remove_item')}
                          aria-label={t('albums.remove_item')}
                          className="flex h-6 w-6 items-center justify-center rounded-full bg-black/65 text-white hover:bg-rose-600"
                        >
                          <Trash2 className="h-3 w-3" />
                        </button>
                      </>
                    )}
                  </div>
                </div>
              )
            })}
          </div>
        )}

        {modalMode && (
          <AlbumFormModal
            key={modalMode === 'create' ? 'create' : modalMode.id}
            userId={userId}
            initialAlbum={modalMode === 'create' ? null : modalMode}
            onClose={() => setModalMode(null)}
          />
        )}
      </Card>
    )
  }

  return (
    <Card className="space-y-4">
      <div className="flex items-center justify-between gap-3">
        <div>
          <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
            {t('albums.title')}
          </h2>
          <p className="text-xs text-slate-500 dark:text-slate-400">{t('albums.subtitle')}</p>
        </div>
        {isOwner && (
          <Button size="sm" onClick={() => setModalMode('create')}>
            <FolderPlus className="h-4 w-4" />
            <span>{t('albums.create')}</span>
          </Button>
        )}
      </div>

      {albumsQuery.isLoading ? (
        <div className="flex items-center justify-center gap-2 py-10 text-sm text-slate-500">
          <Spinner className="text-sky-600 dark:text-sky-400" />
          <span>{t('social.loading')}</span>
        </div>
      ) : albumsQuery.isError ? (
        <Alert variant="error">
          <p className="mb-2">{t('albums.load_error')}</p>
          <Button variant="outline" size="sm" onClick={() => void albumsQuery.refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      ) : (albumsQuery.data?.length ?? 0) === 0 ? (
        <div className="flex flex-col items-center justify-center gap-2 rounded-2xl border border-dashed border-slate-300 py-10 text-center text-xs text-slate-500 dark:border-slate-700 dark:text-slate-400">
          <Images className="h-8 w-8 opacity-40" />
          <p>{t('albums.empty')}</p>
        </div>
      ) : (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 md:grid-cols-3">
          {albumsQuery.data?.map((album) => {
            const VisIcon = VISIBILITY_ICON[album.visibility]
            return (
              <button
                key={album.id}
                type="button"
                onClick={() => setSelectedAlbumId(album.id)}
                className="group overflow-hidden rounded-2xl border border-slate-200/90 bg-slate-50/70 text-left transition hover:border-sky-400 hover:shadow-sm dark:border-slate-800 dark:bg-[#1A2234]/70"
              >
                <div className="relative aspect-[4/3] w-full overflow-hidden bg-gradient-to-br from-sky-600/20 via-indigo-500/15 to-cyan-500/20">
                  {album.coverUrl ? (
                    <img
                      src={album.coverUrl}
                      alt=""
                      loading="lazy"
                      className="h-full w-full object-cover transition duration-200 group-hover:scale-105"
                    />
                  ) : (
                    <div className="flex h-full w-full items-center justify-center text-slate-400">
                      <Images className="h-9 w-9 opacity-50" />
                    </div>
                  )}
                  <span className="absolute bottom-2 right-2 rounded-full bg-black/60 px-2 py-0.5 text-[11px] font-semibold text-white backdrop-blur-xs">
                    {t('albums.item_count', { count: album.itemCount })}
                  </span>
                </div>
                <div className="p-3">
                  <div className="flex items-center justify-between gap-2">
                    <p className="truncate text-sm font-bold text-slate-900 dark:text-slate-100">
                      {album.title}
                    </p>
                    <VisIcon
                      className="h-3.5 w-3.5 shrink-0 text-slate-400"
                      aria-label={t(`social.visibility_${album.visibility.toLowerCase()}`)}
                    />
                  </div>
                  {album.description && (
                    <p className="mt-0.5 line-clamp-1 text-xs text-slate-500 dark:text-slate-400">
                      {album.description}
                    </p>
                  )}
                </div>
              </button>
            )
          })}
        </div>
      )}

      {modalMode && (
        <AlbumFormModal
          key={modalMode === 'create' ? 'create' : modalMode.id}
          userId={userId}
          initialAlbum={modalMode === 'create' ? null : modalMode}
          onClose={() => setModalMode(null)}
        />
      )}
    </Card>
  )
}

function AlbumFormModal({
  userId,
  initialAlbum,
  onClose,
}: {
  userId: string
  initialAlbum: AlbumSummary | null
  onClose: () => void
}) {
  const { t } = useTranslation()
  const queryClient = useQueryClient()
  const [title, setTitle] = useState(initialAlbum?.title ?? '')
  const [description, setDescription] = useState(initialAlbum?.description ?? '')
  const [visibility, setVisibility] = useState<Visibility>(initialAlbum?.visibility ?? 'Friends')

  const saveMutation = useMutation({
    mutationFn: () =>
      initialAlbum
        ? albumsApi.update(initialAlbum.id, {
            title: title.trim(),
            description: description.trim() || null,
            visibility,
          })
        : albumsApi.create({
            title: title.trim(),
            description: description.trim() || null,
            visibility,
          }),
    onSuccess: () => {
      toast.success(initialAlbum ? t('albums.updated') : t('albums.created'))
      void queryClient.invalidateQueries({ queryKey: ['albums', userId] })
      if (initialAlbum) {
        void queryClient.invalidateQueries({ queryKey: ['album-detail', initialAlbum.id] })
      }
      onClose()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label={initialAlbum ? t('albums.edit') : t('albums.create')}
      onClick={onClose}
      className="fixed inset-0 z-[110] flex items-center justify-center bg-slate-950/65 p-4 backdrop-blur-xs"
    >
      <div
        onClick={(event) => event.stopPropagation()}
        className="w-full max-w-md rounded-2xl border border-slate-200 bg-white p-5 shadow-2xl dark:border-slate-800 dark:bg-[#121826]"
      >
        <div className="mb-4 flex items-center justify-between">
          <h3 className="text-base font-bold text-slate-900 dark:text-slate-100">
            {initialAlbum ? t('albums.edit') : t('albums.create')}
          </h3>
          <button
            type="button"
            onClick={onClose}
            aria-label={t('common.cancel')}
            className="rounded-full p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700 dark:hover:bg-slate-800"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <form
          onSubmit={(event) => {
            event.preventDefault()
            if (title.trim().length === 0) {
              return
            }
            saveMutation.mutate()
          }}
          className="space-y-3"
        >
          <div>
            <label
              htmlFor="album-title-input"
              className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-200"
            >
              {t('albums.field_title')}
            </label>
            <input
              id="album-title-input"
              value={title}
              onChange={(event) => setTitle(event.target.value)}
              maxLength={100}
              required
              placeholder={t('albums.title_placeholder')}
              className="h-10 w-full rounded-xl border border-slate-200 bg-slate-50 px-3 text-sm outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
            />
          </div>

          <div>
            <label
              htmlFor="album-desc-input"
              className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-200"
            >
              {t('albums.field_description')}
            </label>
            <textarea
              id="album-desc-input"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
              maxLength={500}
              rows={3}
              placeholder={t('albums.desc_placeholder')}
              className="w-full resize-none rounded-xl border border-slate-200 bg-slate-50 p-3 text-sm outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
            />
          </div>

          <div>
            <label
              htmlFor="album-vis-select"
              className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-200"
            >
              {t('social.visibility')}
            </label>
            <select
              id="album-vis-select"
              value={visibility}
              onChange={(event) => setVisibility(event.target.value as Visibility)}
              className="h-10 w-full rounded-xl border border-slate-200 bg-slate-50 px-3 text-sm font-medium outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
            >
              <option value="Public">{t('social.visibility_public')}</option>
              <option value="Friends">{t('social.visibility_friends')}</option>
              <option value="OnlyMe">{t('social.visibility_onlyme')}</option>
            </select>
          </div>

          <div className="flex items-center justify-end gap-2 pt-2">
            <Button variant="ghost" size="sm" onClick={onClose}>
              {t('common.cancel')}
            </Button>
            <Button type="submit" size="sm" disabled={saveMutation.isPending || title.trim().length === 0}>
              {saveMutation.isPending ? t('common.saving') : t('common.save')}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}
