import { useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQueryClient } from '@tanstack/react-query'
import { Film, ImagePlus, Loader2, Play, Send, Sparkles, X } from 'lucide-react'
import { aiApi } from '../../api/ai'
import { mediaApi } from '../../api/media'
import { postsApi } from '../../api/posts'
import type { AiWritingTone, MediaResourceType, MyProfile, Visibility } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import {
  ACCEPT_IMAGE,
  ACCEPT_VIDEO,
  formatDuration,
  formatFileSize,
  validateMediaFile,
} from '../../lib/mediaValidation'
import { useAuthStore } from '../../stores/authStore'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Avatar } from './Avatar'

const MAX_MEDIA = 10

interface UploadedPostMedia {
  id: string
  url: string
  thumbnailUrl: string | null
  resourceType: 'Image' | 'Video'
  originalFilename: string | null
  sizeBytes: number
  durationSeconds: number | null
}

/**
 * Hộp soạn bài trên bảng tin: nội dung, phạm vi hiển thị và Ảnh / Video
 * (hai nút icon riêng biệt, tuyệt đối không cho đăng tệp tài liệu).
 */
export function PostComposer({ onPosted }: { onPosted: () => void }) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const user = useAuthStore((state) => state.user)
  const cachedProfile = user ? queryClient.getQueryData<MyProfile>(['profile', 'me', user.id]) : undefined
  const defaultVisibility: Visibility = cachedProfile?.defaultPostVisibility ?? 'Friends'

  const [content, setContent] = useState('')
  const [selectedVisibility, setSelectedVisibility] = useState<Visibility | null>(null)
  const visibility = selectedVisibility ?? defaultVisibility
  const [mediaItems, setMediaItems] = useState<UploadedPostMedia[]>([])
  const [uploading, setUploading] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [aiPanelOpen, setAiPanelOpen] = useState(false)
  const [aiTopic, setAiTopic] = useState('')
  const [aiTone, setAiTone] = useState<AiWritingTone>('Friendly')
  const [aiLoading, setAiLoading] = useState(false)
  const imageInputRef = useRef<HTMLInputElement | null>(null)
  const videoInputRef = useRef<HTMLInputElement | null>(null)

  if (!user) {
    return null
  }

  const handleFiles = async (files: FileList | null, kind: Extract<MediaResourceType, 'Image' | 'Video'>) => {
    if (!files || files.length === 0) {
      return
    }

    const room = MAX_MEDIA - mediaItems.length
    const selected = Array.from(files).slice(0, Math.max(room, 0))

    if (files.length > room) {
      toast.error(t('social.too_many_images', { max: MAX_MEDIA }))
    }

    setUploading(true)
    try {
      for (const file of selected) {
        const validation = validateMediaFile(file, [kind])
        if (!validation.ok) {
          toast.error(t(validation.errorKey))
          continue
        }

        const signature = await mediaApi.getSignature('Post', kind)
        const uploaded = await mediaApi.upload(signature, file)
        const asset = await mediaApi.register({
          providerPublicId: uploaded.providerPublicId,
          url: uploaded.url,
          thumbnailUrl: uploaded.thumbnailUrl ?? (kind === 'Image' ? uploaded.url : null),
          mimeType: uploaded.mimeType,
          sizeBytes: uploaded.sizeBytes,
          width: uploaded.width ?? null,
          height: uploaded.height ?? null,
          context: 'Post',
          originalFilename: uploaded.originalFilename ?? file.name,
          durationSeconds: uploaded.durationSeconds ?? null,
        })

        setMediaItems((current) => [
          ...current,
          {
            id: asset.id,
            url: asset.url,
            thumbnailUrl: asset.thumbnailUrl,
            resourceType: kind,
            originalFilename: asset.originalFilename ?? file.name,
            sizeBytes: asset.sizeBytes ?? uploaded.sizeBytes,
            durationSeconds: asset.durationSeconds ?? uploaded.durationSeconds ?? null,
          },
        ])
      }
    } catch (error) {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    } finally {
      setUploading(false)
      if (kind === 'Image' && imageInputRef.current) {
        imageInputRef.current.value = ''
      }
      if (kind === 'Video' && videoInputRef.current) {
        videoInputRef.current.value = ''
      }
    }
  }

  const submit = async () => {
    const trimmed = content.trim()
    if (trimmed.length === 0 && mediaItems.length === 0) {
      toast.error(t('social.content_required'))
      return
    }

    setSubmitting(true)
    try {
      await postsApi.create({
        content: trimmed.length > 0 ? trimmed : null,
        visibility,
        mediaIds: mediaItems.map((item) => item.id),
      })
      setContent('')
      setMediaItems([])
      setSelectedVisibility(null)
      toast.success(t('social.posted'))
      onPosted()
    } catch (error) {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    } finally {
      setSubmitting(false)
    }
  }

  const generateAiPost = async () => {
    const topic = (aiTopic.trim() || content.trim())
    if (!topic || aiLoading) {
      return
    }
    setAiLoading(true)
    try {
      const res = await aiApi.writingAssist({
        topic,
        tone: aiTone,
        language: i18n.language,
      })
      setContent(res.suggestedContent)
      setAiPanelOpen(false)
      setAiTopic('')
      toast.success(t('ai.writing_applied'))
    } catch (error) {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    } finally {
      setAiLoading(false)
    }
  }

  return (
    <div className="mb-6 rounded-2xl border border-slate-200/90 bg-white p-4 shadow-xs dark:border-slate-800 dark:bg-[#121826]">
      <div className="flex gap-3">
        <Avatar name={user.displayName} url={user.avatarUrl} size="md" />
        <div className="min-w-0 flex-1">
          <textarea
            value={content}
            onChange={(event) => setContent(event.target.value)}
            placeholder={t('social.composer_placeholder')}
            rows={3}
            maxLength={5000}
            className="w-full resize-none rounded-xl border border-slate-200 bg-slate-50/80 p-3 text-sm outline-none transition-colors focus:border-sky-400 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100 dark:focus:bg-[#0B0F1A]"
          />

          {mediaItems.length > 0 && (
            <div className="mt-2 grid grid-cols-3 gap-2 sm:grid-cols-4">
              {mediaItems.map((item) => (
                <div key={item.id} className="relative overflow-hidden rounded-lg bg-slate-900">
                  {item.resourceType === 'Video' ? (
                    <div className="relative h-20 w-full">
                      {item.thumbnailUrl ? (
                        <img src={item.thumbnailUrl} alt="" className="h-full w-full object-cover opacity-80" />
                      ) : (
                        <video
                          src={item.url}
                          muted
                          preload="metadata"
                          className="h-full w-full object-cover opacity-80"
                        />
                      )}
                      <span className="pointer-events-none absolute inset-0 flex items-center justify-center">
                        <span className="flex h-7 w-7 items-center justify-center rounded-full bg-black/65 text-white">
                          <Play className="ml-0.5 h-3.5 w-3.5 fill-current" />
                        </span>
                      </span>
                      <span className="pointer-events-none absolute bottom-1 left-1 rounded bg-black/70 px-1.5 py-0.5 text-[10px] font-semibold text-white">
                        {formatDuration(item.durationSeconds) ?? formatFileSize(item.sizeBytes)}
                      </span>
                    </div>
                  ) : (
                    <img src={item.url} alt="" className="h-20 w-full object-cover" />
                  )}
                  <button
                    type="button"
                    onClick={() => setMediaItems((current) => current.filter((m) => m.id !== item.id))}
                    className="absolute right-1 top-1 rounded-full bg-slate-900/80 p-1 text-white hover:bg-rose-600"
                    aria-label={t('social.remove_image')}
                  >
                    <X className="h-3 w-3" />
                  </button>
                </div>
              ))}
            </div>
          )}

          <div className="mt-3 flex flex-wrap items-center gap-1.5">
            <input
              ref={imageInputRef}
              type="file"
              accept={ACCEPT_IMAGE}
              multiple
              hidden
              onChange={(event) => void handleFiles(event.target.files, 'Image')}
            />
            <input
              ref={videoInputRef}
              type="file"
              accept={ACCEPT_VIDEO}
              multiple
              hidden
              onChange={(event) => void handleFiles(event.target.files, 'Video')}
            />

            {/* Hai nút icon riêng cho Ảnh (≤ 5 MB) và Video (≤ 250 MB) — không cho phép tài liệu trên bảng tin */}
            <Button
              variant="outline"
              size="sm"
              onClick={() => imageInputRef.current?.click()}
              disabled={uploading || submitting || mediaItems.length >= MAX_MEDIA}
              title={t('social.add_image_hint')}
              aria-label={t('social.add_images')}
              className="px-2.5"
            >
              {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <ImagePlus className="h-4 w-4" />}
            </Button>

            <Button
              variant="outline"
              size="sm"
              onClick={() => videoInputRef.current?.click()}
              disabled={uploading || submitting || mediaItems.length >= MAX_MEDIA}
              title={t('social.add_video_hint')}
              aria-label={t('social.add_videos')}
              className="px-2.5"
            >
              {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Film className="h-4 w-4" />}
            </Button>

            <Button
              variant={aiPanelOpen ? 'soft' : 'outline'}
              size="sm"
              onClick={() => setAiPanelOpen((open) => !open)}
              disabled={submitting}
              title={t('ai.writing_btn')}
              aria-label={t('ai.writing_btn')}
              className="gap-1.5"
            >
              <Sparkles className="h-3.5 w-3.5 text-sky-500" />
              <span className="hidden sm:inline">{t('ai.writing_btn')}</span>
            </Button>

            <select
              value={visibility}
              onChange={(event) => setSelectedVisibility(event.target.value as Visibility)}
              className="h-8 rounded-xl border border-slate-200 bg-slate-50 px-2.5 text-xs font-semibold text-slate-700 outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200"
              aria-label={t('social.visibility')}
            >
              <option value="Public">{t('social.visibility_public')}</option>
              <option value="Friends">{t('social.visibility_friends')}</option>
              <option value="OnlyMe">{t('social.visibility_onlyme')}</option>
            </select>

            <span className="ml-auto text-xs text-slate-400">{content.length}/5000</span>

            <Button size="sm" onClick={() => void submit()} disabled={submitting || uploading}>
              {submitting ? <Loader2 className="h-4 w-4 animate-spin" /> : <Send className="h-4 w-4" />}
              {submitting ? t('social.composer_posting') : t('social.composer_submit')}
            </Button>
          </div>

          {aiPanelOpen && (
            <div className="mt-3 space-y-2 rounded-xl border border-sky-200/80 bg-sky-50/50 p-3 dark:border-sky-500/20 dark:bg-sky-500/10">
              <div className="flex flex-wrap items-center gap-2">
                <input
                  value={aiTopic}
                  onChange={(event) => setAiTopic(event.target.value)}
                  placeholder={t('ai.writing_topic_placeholder')}
                  maxLength={500}
                  className="h-8 min-w-[180px] flex-1 rounded-lg border border-slate-200 bg-white px-2.5 text-xs outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
                />
                <select
                  value={aiTone}
                  onChange={(event) => setAiTone(event.target.value as AiWritingTone)}
                  className="h-8 rounded-lg border border-slate-200 bg-white px-2 text-xs font-semibold dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200"
                >
                  <option value="Friendly">{t('ai.tone_friendly')}</option>
                  <option value="Professional">{t('ai.tone_professional')}</option>
                  <option value="Funny">{t('ai.tone_funny')}</option>
                  <option value="Concise">{t('ai.tone_concise')}</option>
                </select>
                <Button
                  size="sm"
                  onClick={() => void generateAiPost()}
                  disabled={aiLoading || (aiTopic.trim().length === 0 && content.trim().length === 0)}
                >
                  {aiLoading ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <Sparkles className="h-3.5 w-3.5" />}
                  {t('ai.writing_generate')}
                </Button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
