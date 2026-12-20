import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Download, Flag, Forward, Globe2, Lock, MessageCircle, MoreHorizontal, Pencil, Play, ThumbsUp, Trash2, Users } from 'lucide-react'
import { commentsApi } from '../../api/comments'
import { postsApi } from '../../api/posts'
import type { Comment, MediaItem, Post, PostReactionType, Visibility } from '../../api/types'
import { useAuthStore } from '../../stores/authStore'
import { ReportModal } from './ReportModal'
import { PostReactionsModal } from './PostReactionsModal'
import { formatCompactCount, POST_REACTION_MAP, POST_REACTIONS } from './postReactions'
import { Button } from '../ui/Button'
import { Alert, Spinner } from '../ui/Feedback'
import { Avatar } from './Avatar'
import { ImageZoomBadge } from '../ui/ImageLightbox'
import { timeAgo } from '../../lib/format'
import { formatDuration, formatFileSize, triggerFileDownload } from '../../lib/mediaValidation'
import { imageViewer } from '../../stores/imageViewerStore'
import { mediaPreview } from '../../stores/mediaPreviewStore'
import { toast } from '../../stores/toastStore'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'

const visibilityIcon = {
  Public: Globe2,
  Friends: Users,
  OnlyMe: Lock,
} as const

/** Hiển thị một bài viết kèm thích / bình luận / chia sẻ. */
export function PostCard({ post, onChange }: { post: Post; onChange: () => void }) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [showComments, setShowComments] = useState(false)
  const [showReactionsModal, setShowReactionsModal] = useState(false)
  const [pickerOpen, setPickerOpen] = useState(false)
  const [editing, setEditing] = useState(false)
  const [menuOpen, setMenuOpen] = useState(false)
  const [reportingPost, setReportingPost] = useState(false)
  const [draft, setDraft] = useState(post.content ?? '')
  const [draftVisibility, setDraftVisibility] = useState<Visibility>(post.visibility)
  const menuRef = useRef<HTMLDivElement | null>(null)
  const pickerCloseTimerRef = useRef<number | null>(null)

  useEffect(() => {
    return () => {
      if (pickerCloseTimerRef.current !== null) {
        window.clearTimeout(pickerCloseTimerRef.current)
      }
    }
  }, [])

  const openPicker = () => {
    if (pickerCloseTimerRef.current !== null) {
      window.clearTimeout(pickerCloseTimerRef.current)
      pickerCloseTimerRef.current = null
    }
    setPickerOpen(true)
  }

  const scheduleClosePicker = () => {
    if (pickerCloseTimerRef.current !== null) {
      window.clearTimeout(pickerCloseTimerRef.current)
    }
    pickerCloseTimerRef.current = window.setTimeout(() => {
      setPickerOpen(false)
      pickerCloseTimerRef.current = null
    }, 180)
  }

  useEffect(() => {
    if (!menuOpen) {
      return
    }
    const handlePointerDown = (event: MouseEvent) => {
      if (menuRef.current && !menuRef.current.contains(event.target as Node)) {
        setMenuOpen(false)
      }
    }
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false)
      }
    }
    document.addEventListener('mousedown', handlePointerDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('mousedown', handlePointerDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [menuOpen])

  const updateMutation = useMutation({
    mutationFn: () =>
      postsApi.update(post.id, { content: draft.trim() || null, visibility: draftVisibility }),
    onSuccess: () => {
      setEditing(false)
      toast.success(t('social.post_updated'))
      onChange()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const activeReaction: PostReactionType | null =
    post.myReaction ?? (post.likedByMe ? 'Like' : null)
  const topReactions =
    post.reactionSummary && post.reactionSummary.length > 0
      ? post.reactionSummary.slice(0, 3)
      : post.likeCount > 0
        ? [{ type: 'Like' as PostReactionType, count: post.likeCount }]
        : []

  const reactMutation = useMutation({
    mutationFn: (targetType?: PostReactionType) => {
      if (targetType) {
        return activeReaction === targetType
          ? postsApi.unlike(post.id)
          : postsApi.like(post.id, targetType)
      }
      return activeReaction ? postsApi.unlike(post.id) : postsApi.like(post.id, 'Like')
    },
    onSuccess: () => {
      setPickerOpen(false)
      onChange()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const shareMutation = useMutation({
    mutationFn: () => postsApi.create({ sharedPostId: post.id, visibility: 'Friends' }),
    onSuccess: () => {
      toast.success(t('social.shared'))
      onChange()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const deleteMutation = useMutation({
    mutationFn: () => postsApi.remove(post.id),
    onSuccess: () => {
      toast.success(t('social.post_deleted'))
      onChange()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const VisibilityIcon = visibilityIcon[post.visibility]

  return (
    <article className="mb-4 rounded-2xl border border-slate-200/90 bg-white p-4 sm:p-5 shadow-xs dark:border-slate-800 dark:bg-[#121826]">
      <header className="mb-3 flex items-start gap-3">
        <Link
          to={`/users/${post.author.id}`}
          className="shrink-0 rounded-full transition-opacity hover:opacity-90 focus:outline-none focus-visible:ring-2 focus-visible:ring-sky-500"
        >
          <Avatar name={post.author.displayName} url={post.author.avatarUrl} size="md" />
        </Link>
        <div className="min-w-0 flex-1">
          <Link
            to={`/users/${post.author.id}`}
            className="inline-block max-w-full truncate text-sm font-semibold text-slate-800 transition-colors hover:text-sky-600 hover:underline dark:text-slate-100 dark:hover:text-sky-400"
          >
            {post.author.displayName}
          </Link>
          <p className="flex items-center gap-1.5 text-xs text-slate-500 dark:text-slate-400">
            <Link
              to={`/users/${post.author.id}`}
              className="truncate transition-colors hover:text-sky-600 hover:underline dark:hover:text-sky-400"
            >
              @{post.author.userName}
            </Link>
            <span aria-hidden="true">·</span>
            <span>{timeAgo(post.createdAt, i18n.language)}</span>
            <VisibilityIcon
              className="h-3 w-3"
              aria-label={t(`social.visibility_${post.visibility.toLowerCase()}`)}
            />
          </p>
        </div>
        <div ref={menuRef} className="relative">
          <Button
            variant="ghost"
            size="sm"
            onClick={() => setMenuOpen((value) => !value)}
            aria-label={t('social.post_options')}
            aria-expanded={menuOpen}
            title={t('social.post_options')}
          >
            <MoreHorizontal className="h-4 w-4 text-slate-500 dark:text-slate-400" />
          </Button>
          {menuOpen && (
            <div
              role="menu"
              className="absolute right-0 z-20 mt-1 w-44 rounded-xl border border-slate-200 bg-white p-1.5 shadow-lg dark:border-slate-700 dark:bg-[#1A2234]"
            >
              {post.isMine ? (
                <>
                  <button
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setMenuOpen(false)
                      setDraft(post.content ?? '')
                      setDraftVisibility(post.visibility)
                      setEditing(true)
                    }}
                    className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-xs font-medium text-slate-700 transition-colors hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-800"
                  >
                    <Pencil className="h-3.5 w-3.5" />
                    <span>{t('social.edit_post')}</span>
                  </button>
                  <button
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setMenuOpen(false)
                      if (window.confirm(t('social.confirm_delete_post'))) {
                        deleteMutation.mutate()
                      }
                    }}
                    disabled={deleteMutation.isPending}
                    className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-xs font-medium text-rose-600 transition-colors hover:bg-rose-50 disabled:opacity-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                    <span>{t('social.delete_post')}</span>
                  </button>
                </>
              ) : (
                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setMenuOpen(false)
                    setReportingPost(true)
                  }}
                  className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-xs font-medium text-rose-600 transition-colors hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
                >
                  <Flag className="h-3.5 w-3.5" />
                  <span>{t('report.report_post')}</span>
                </button>
              )}
            </div>
          )}
        </div>
      </header>

      {editing ? (
        <div className="mb-3">
          <textarea
            value={draft}
            onChange={(event) => setDraft(event.target.value)}
            rows={3}
            maxLength={5000}
            className="w-full resize-none rounded-xl border border-slate-200 bg-slate-50 p-3 text-sm outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
          />
          <div className="mt-2 flex items-center gap-2">
            <select
              value={draftVisibility}
              onChange={(event) => setDraftVisibility(event.target.value as Visibility)}
              className="h-8 rounded-xl border border-slate-200 bg-white px-2.5 text-xs font-semibold dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200"
              aria-label={t('social.visibility')}
            >
              <option value="Public">{t('social.visibility_public')}</option>
              <option value="Friends">{t('social.visibility_friends')}</option>
              <option value="OnlyMe">{t('social.visibility_onlyme')}</option>
            </select>
            <Button size="sm" onClick={() => updateMutation.mutate()} disabled={updateMutation.isPending}>
              {updateMutation.isPending ? t('common.saving') : t('common.save')}
            </Button>
            <Button variant="ghost" size="sm" onClick={() => setEditing(false)}>
              {t('common.cancel')}
            </Button>
          </div>
        </div>
      ) : (
        post.content && (
          <p className="mb-3 whitespace-pre-wrap break-words text-sm text-slate-700 dark:text-slate-200">
            {post.content}
          </p>
        )
      )}

      {post.media.length > 0 && (
        <PostMediaGrid
          media={post.media}
          caption={post.content}
          authorName={post.author.displayName}
          createdAt={post.createdAt}
        />
      )}

      {post.sharedPost && (
        <div className="mb-3 rounded-xl border border-slate-200 p-3 dark:border-slate-700">
          <Link
            to={`/users/${post.sharedPost.author.id}`}
            className="mb-1 inline-block text-xs font-semibold text-slate-600 transition-colors hover:text-sky-600 hover:underline dark:text-slate-300 dark:hover:text-sky-400"
          >
            {post.sharedPost.author.displayName}
          </Link>
          {post.sharedPost.content && (
            <p className="whitespace-pre-wrap break-words text-sm text-slate-600 dark:text-slate-300">
              {post.sharedPost.content}
            </p>
          )}
          {post.sharedPost.media.length > 0 && (
            <div className="mt-2">
              <PostMediaGrid
                media={post.sharedPost.media}
                caption={post.sharedPost.content}
                authorName={post.sharedPost.author.displayName}
                createdAt={post.sharedPost.createdAt}
                compact
              />
            </div>
          )}
        </div>
      )}

      <footer className="flex items-center gap-1 border-t border-slate-100 pt-2 text-xs text-slate-500 dark:border-slate-800 dark:text-slate-400">
        <div
          className="relative"
          onMouseEnter={openPicker}
          onMouseLeave={scheduleClosePicker}
        >
          {pickerOpen && (
            <div
              role="menu"
              aria-label={t('social.reactions_title')}
              onMouseEnter={openPicker}
              onMouseLeave={scheduleClosePicker}
              className="absolute bottom-full left-0 z-30 mb-1.5 flex items-center gap-1 rounded-full border border-slate-200 bg-white px-2 py-1.5 shadow-xl dark:border-slate-700 dark:bg-[#1E2330]"
            >
              {POST_REACTIONS.map((item) => {
                const isSelected = activeReaction === item.type
                return (
                  <button
                    key={item.type}
                    type="button"
                    role="menuitem"
                    disabled={reactMutation.isPending}
                    onClick={() => reactMutation.mutate(item.type)}
                    title={t(item.labelKey)}
                    aria-label={t(item.labelKey)}
                    className={`flex h-9 w-9 items-center justify-center rounded-full text-xl leading-none transition-transform duration-150 hover:-translate-y-1 hover:scale-125 ${
                      isSelected ? 'bg-slate-100 ring-2 ring-sky-400 dark:bg-white/10' : ''
                    }`}
                  >
                    {item.emoji}
                  </button>
                )
              })}
            </div>
          )}

          <Button
            variant="ghost"
            size="sm"
            onClick={() => reactMutation.mutate(undefined)}
            disabled={reactMutation.isPending}
            className={activeReaction ? POST_REACTION_MAP[activeReaction].buttonActiveClass : undefined}
          >
            {activeReaction && activeReaction !== 'Like' ? (
              <span className="text-sm leading-none">{POST_REACTION_MAP[activeReaction].emoji}</span>
            ) : (
              <ThumbsUp className="h-4 w-4" />
            )}
            <span>{formatCompactCount(post.likeCount, i18n.language)}</span>
          </Button>
        </div>

        <Button variant="ghost" size="sm" onClick={() => setShowComments((value) => !value)}>
          <MessageCircle className="h-4 w-4" />
          <span>{formatCompactCount(post.commentCount, i18n.language)}</span>
        </Button>

        <Button
          variant="ghost"
          size="sm"
          onClick={() => {
            if (window.confirm(t('social.confirm_share'))) {
              shareMutation.mutate()
            }
          }}
          disabled={shareMutation.isPending}
        >
          <Forward className="h-4 w-4" />
          <span>{formatCompactCount(post.shareCount, i18n.language)}</span>
        </Button>

        {topReactions.length > 0 ? (
          <button
            type="button"
            onClick={() => setShowReactionsModal(true)}
            aria-label={t('social.reactions_view_list')}
            title={t('social.reactions_view_list')}
            className="ml-auto flex items-center rounded-full px-1.5 py-1 transition-colors hover:bg-slate-100 dark:hover:bg-white/10"
          >
            <span className="flex items-center -space-x-1.5">
              {topReactions.map((entry, idx) => {
                const meta = POST_REACTION_MAP[entry.type]
                return (
                  <span
                    key={entry.type}
                    style={{ zIndex: topReactions.length - idx }}
                    className={`flex h-5 w-5 items-center justify-center rounded-full text-[11px] leading-none ring-2 ring-white dark:ring-[#121826] ${meta.badgeBgClass}`}
                  >
                    {meta.emoji}
                  </span>
                )
              })}
            </span>
          </button>
        ) : (
          <span className="ml-auto flex items-center gap-1">
            <VisibilityIcon className="h-3 w-3" />
            {t(`social.visibility_${post.visibility.toLowerCase()}`)}
          </span>
        )}
      </footer>

      {showReactionsModal && (
        <PostReactionsModal
          postId={post.id}
          initialCounts={post.reactionSummary}
          initialTotal={post.likeCount}
          onClose={() => setShowReactionsModal(false)}
        />
      )}

      {showComments && (
        <CommentSection
          post={post}
          onChange={() => {
            queryClient.invalidateQueries({ queryKey: ['comments', post.id] })
            onChange()
          }}
        />
      )}

      {reportingPost && (
        <ReportModal
          targetType="Post"
          targetId={post.id}
          targetLabel={post.author.displayName}
          onClose={() => setReportingPost(false)}
        />
      )}
    </article>
  )
}

function CommentSection({ post, onChange }: { post: Post; onChange: () => void }) {
  const { t, i18n } = useTranslation()
  const [draft, setDraft] = useState('')
  const [replyTo, setReplyTo] = useState<Comment | null>(null)

  const commentsQuery = useQuery({
    queryKey: ['comments', post.id],
    queryFn: () => commentsApi.list(post.id),
  })

  const createMutation = useMutation({
    mutationFn: () => commentsApi.create(post.id, draft.trim(), replyTo?.id),
    onSuccess: () => {
      setDraft('')
      setReplyTo(null)
      toast.success(t('social.comment_added'))
      onChange()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  return (
    <div className="mt-3 border-t border-slate-100 pt-3 dark:border-slate-800">
      {commentsQuery.isLoading ? (
        <div className="flex items-center gap-2 text-xs text-slate-500">
          <Spinner /> {t('social.loading')}
        </div>
      ) : commentsQuery.isError ? (
        <Alert variant="error">{t('common.error')}</Alert>
      ) : (commentsQuery.data?.items.length ?? 0) === 0 ? (
        <p className="text-xs text-slate-400">{t('social.comments_empty')}</p>
      ) : (
        <ul className="space-y-3">
          {commentsQuery.data?.items.map((comment) => (
            <CommentItem
              key={comment.id}
              comment={comment}
              onChange={onChange}
              onReply={() => setReplyTo(comment)}
            />
          ))}
        </ul>
      )}

      <form
        className="mt-3 flex items-center gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          if (!createMutation.isPending && draft.trim().length > 0) {
            createMutation.mutate()
          }
        }}
      >
        <input
          value={draft}
          onChange={(event) => setDraft(event.target.value)}
          placeholder={replyTo ? t('social.reply_to', { name: replyTo.author.displayName }) : t('social.comment_placeholder')}
          maxLength={2000}
          className="h-9 min-w-0 flex-1 rounded-xl border border-slate-200 bg-slate-50 px-3 text-sm outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
        />
        {replyTo && (
          <Button type="button" variant="ghost" size="sm" onClick={() => setReplyTo(null)}>
            {t('common.cancel')}
          </Button>
        )}
        <Button
          type="submit"
          size="sm"
          disabled={createMutation.isPending || draft.trim().length === 0}
        >
          {t('social.send')}
        </Button>
      </form>
      <p className="mt-1 text-[11px] text-slate-400">{timeAgo(post.createdAt, i18n.language)}</p>
    </div>
  )
}

function CommentItem({
  comment,
  onChange,
  onReply,
}: {
  comment: Comment
  onChange: () => void
  onReply: () => void
}) {
  const { t, i18n } = useTranslation()
  const currentUserId = useAuthStore((state) => state.user?.id)
  const [showReplies, setShowReplies] = useState(false)
  const [reportingComment, setReportingComment] = useState(false)

  const repliesQuery = useQuery({
    queryKey: ['replies', comment.id],
    queryFn: () => commentsApi.replies(comment.id),
    enabled: showReplies,
  })

  const deleteMutation = useMutation({
    mutationFn: () => commentsApi.remove(comment.id),
    onSuccess: onChange,
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  return (
    <li className="text-sm">
      <div className="flex items-start gap-2">
        <Link
          to={`/users/${comment.author.id}`}
          className="shrink-0 rounded-full transition-opacity hover:opacity-90"
        >
          <Avatar name={comment.author.displayName} url={comment.author.avatarUrl} size="sm" />
        </Link>
        <div className="min-w-0 flex-1">
          <p className="text-xs font-semibold text-slate-700 dark:text-slate-200">
            <Link
              to={`/users/${comment.author.id}`}
              className="transition-colors hover:text-sky-600 hover:underline dark:hover:text-sky-400"
            >
              {comment.author.displayName}
            </Link>
            <span className="ml-2 font-normal text-slate-400">{timeAgo(comment.createdAt, i18n.language)}</span>
          </p>
          <p className="whitespace-pre-wrap break-words text-slate-700 dark:text-slate-200">{comment.content}</p>
          <div className="mt-1 flex items-center gap-3 text-xs text-slate-500">
            <button type="button" className="hover:text-sky-600" onClick={onReply}>
              {t('social.reply')}
            </button>
            <button type="button" className="hover:text-rose-600" onClick={() => deleteMutation.mutate()}>
              {t('social.delete_comment')}
            </button>
            {comment.author.id !== currentUserId && (
              <button type="button" className="hover:text-amber-600" onClick={() => setReportingComment(true)}>
                {t('report.report_short')}
              </button>
            )}
            {comment.replyCount > 0 && (
              <button type="button" className="hover:text-sky-600" onClick={() => setShowReplies((v) => !v)}>
                {t('social.view_replies', { count: comment.replyCount })}
              </button>
            )}
          </div>

          {showReplies && (
            <ul className="mt-2 space-y-2 border-l border-slate-200 pl-3 dark:border-slate-700">
              {repliesQuery.isLoading ? (
                <li className="text-xs text-slate-400">{t('social.loading')}</li>
              ) : (
                repliesQuery.data?.items.map((reply) => (
                  <li key={reply.id}>
                    <p className="text-xs font-semibold text-slate-700 dark:text-slate-200">
                      <Link
                        to={`/users/${reply.author.id}`}
                        className="transition-colors hover:text-sky-600 hover:underline dark:hover:text-sky-400"
                      >
                        {reply.author.displayName}
                      </Link>
                    </p>
                    <p className="whitespace-pre-wrap break-words text-slate-700 dark:text-slate-200">
                      {reply.content}
                    </p>
                  </li>
                ))
              )}
            </ul>
          )}
          {reportingComment && (
            <ReportModal
              targetType="Comment"
              targetId={comment.id}
              targetLabel={comment.author.displayName}
              onClose={() => setReportingComment(false)}
            />
          )}
        </div>
      </div>
    </li>
  )
}

function PostMediaGrid({
  media,
  caption,
  authorName,
  createdAt,
  compact = false,
}: {
  media: MediaItem[]
  caption: string | null
  authorName: string
  createdAt: string
  compact?: boolean
}) {
  const { t } = useTranslation()
  const imageOnly = media.filter((m) => m.resourceType !== 'Video' && m.resourceType !== 'File')
  const galleryItems = imageOnly.map((m) => ({
    url: m.url,
    caption,
    senderName: authorName,
    createdAt,
  }))

  return (
    <div
      className={
        media.length === 1
          ? compact
            ? ''
            : 'mb-3'
          : media.length === 2
            ? `${compact ? '' : 'mb-3 '}grid grid-cols-2 gap-2`
            : `${compact ? '' : 'mb-3 '}grid grid-cols-3 gap-2`
      }
    >
      {media.map((item) => {
        if (item.resourceType === 'Video') {
          const duration = formatDuration(item.durationSeconds)
          const sizeLabel = item.sizeBytes ? formatFileSize(item.sizeBytes) : null
          const labelParts = [duration, sizeLabel].filter(Boolean).join(' · ')

          return (
            <div
              key={item.id}
              className="group relative overflow-hidden rounded-xl bg-slate-950"
            >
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
                    senderName: authorName,
                    createdAt,
                  })
                }
                aria-label={t('media.play_video')}
                className="relative block w-full cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-sky-500"
              >
                {item.thumbnailUrl ? (
                  <img
                    src={item.thumbnailUrl}
                    alt=""
                    className={
                      media.length === 1
                        ? compact
                          ? 'max-h-64 w-full object-cover opacity-90'
                          : 'max-h-96 w-full object-cover opacity-90'
                        : 'h-32 w-full object-cover opacity-90'
                    }
                  />
                ) : (
                  <video
                    src={item.url}
                    muted
                    preload="metadata"
                    className={
                      media.length === 1
                        ? compact
                          ? 'max-h-64 w-full object-cover opacity-90'
                          : 'max-h-96 w-full object-cover opacity-90'
                        : 'h-32 w-full object-cover opacity-90'
                    }
                  />
                )}
                <span className="pointer-events-none absolute inset-0 flex items-center justify-center bg-black/20 transition group-hover:bg-black/30">
                  <span className="flex h-11 w-11 items-center justify-center rounded-full bg-black/65 text-white shadow-lg backdrop-blur-xs transition group-hover:scale-105">
                    <Play className="ml-0.5 h-5 w-5 fill-current" />
                  </span>
                </span>
                {labelParts && (
                  <span className="pointer-events-none absolute bottom-2 left-2 rounded-lg bg-black/70 px-2 py-0.5 text-[11px] font-semibold text-white">
                    {labelParts}
                  </span>
                )}
              </button>
              <button
                type="button"
                onClick={() => void triggerFileDownload(item.url, item.originalFilename ?? 'video.mp4')}
                title={t('media.download')}
                aria-label={t('media.download')}
                className="absolute right-2 top-2 flex h-8 w-8 items-center justify-center rounded-full bg-black/60 text-white opacity-0 backdrop-blur-xs transition group-hover:opacity-100 hover:bg-sky-600 focus:opacity-100"
              >
                <Download className="h-3.5 w-3.5" />
              </button>
            </div>
          )
        }

        const imageIdx = imageOnly.findIndex((m) => m.id === item.id)
        return (
          <button
            key={item.id}
            type="button"
            onClick={() => imageViewer.openGallery(galleryItems, Math.max(imageIdx, 0))}
            aria-label={t('lightbox.open_image')}
            className="group relative block w-full cursor-pointer overflow-hidden rounded-xl transition focus:outline-none focus-visible:ring-2 focus-visible:ring-sky-500"
          >
            <img
              src={item.thumbnailUrl ?? item.url}
              alt=""
              className={
                media.length === 1
                  ? compact
                    ? 'max-h-64 w-full rounded-lg object-cover transition-transform duration-200 group-hover:scale-[1.03]'
                    : 'max-h-96 w-full rounded-xl object-cover transition-transform duration-200 group-hover:scale-[1.03]'
                  : 'h-32 w-full rounded-lg object-cover transition-transform duration-200 group-hover:scale-[1.03]'
              }
            />
            <ImageZoomBadge position="top-right" size={media.length === 1 ? 'md' : 'sm'} />
          </button>
        )
      })}
    </div>
  )
}
