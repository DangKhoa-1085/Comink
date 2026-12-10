import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, FileText, MessageSquare, Search, Trash2 } from 'lucide-react'
import { adminApi } from '../api/admin'
import type { AdminCommentItem, AdminPostItem } from '../api/types'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

type ContentTab = 'posts' | 'comments'
type StatusFilter = '' | 'Active' | 'Hidden'

interface PendingModerationAction {
  kind: 'hide-post' | 'restore-post' | 'delete-post' | 'hide-comment' | 'restore-comment' | 'delete-comment'
  id: string
  preview: string
}

/** Trang quản lý bài viết & bình luận cho quản trị viên (xem, ẩn, khôi phục, xóa). */
export function AdminContentPage() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [tab, setTab] = useState<ContentTab>('posts')
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('')
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [pendingAction, setPendingAction] = useState<PendingModerationAction | null>(null)
  const [reason, setReason] = useState('')

  const postsQuery = useInfiniteQuery({
    queryKey: ['admin', 'posts', search, statusFilter],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) =>
      adminApi.listPosts({ cursor: pageParam, limit: 15, search: search || undefined, status: statusFilter }),
    getNextPageParam: (last) => (last.hasMore ? (last.nextCursor ?? undefined) : undefined),
    enabled: tab === 'posts',
  })

  const commentsQuery = useInfiniteQuery({
    queryKey: ['admin', 'comments', search, statusFilter],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) =>
      adminApi.listComments({ cursor: pageParam, limit: 15, search: search || undefined, status: statusFilter }),
    getNextPageParam: (last) => (last.hasMore ? (last.nextCursor ?? undefined) : undefined),
    enabled: tab === 'comments',
  })

  const actionMutation = useMutation({
    mutationFn: async (action: PendingModerationAction) => {
      switch (action.kind) {
        case 'hide-post':
          await adminApi.hidePost(action.id, reason)
          break
        case 'restore-post':
          await adminApi.restorePost(action.id, reason)
          break
        case 'delete-post':
          await adminApi.deletePost(action.id, reason)
          break
        case 'hide-comment':
          await adminApi.hideComment(action.id, reason)
          break
        case 'restore-comment':
          await adminApi.restoreComment(action.id, reason)
          break
        case 'delete-comment':
          await adminApi.deleteComment(action.id, reason)
          break
      }
    },
    onSuccess: () => {
      toast.success(t('admin.content_action_success'))
      setPendingAction(null)
      setReason('')
      void queryClient.invalidateQueries({ queryKey: ['admin', 'posts'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'comments'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'audit-logs'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const activeQuery = tab === 'posts' ? postsQuery : commentsQuery
  const posts: AdminPostItem[] = postsQuery.data?.pages.flatMap((p) => p.items) ?? []
  const comments: AdminCommentItem[] = commentsQuery.data?.pages.flatMap((p) => p.items) ?? []
  const locale = i18n.language === 'vi' ? 'vi-VN' : 'en-US'

  const statusBadge = (status: 'Active' | 'Hidden') =>
    status === 'Active' ? (
      <span className="inline-flex items-center whitespace-nowrap rounded-full bg-emerald-50 px-2.5 py-0.5 text-xs font-medium text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300">
        {t('admin.content_status_active')}
      </span>
    ) : (
      <span className="inline-flex items-center whitespace-nowrap rounded-full bg-amber-50 px-2.5 py-0.5 text-xs font-medium text-amber-700 dark:bg-amber-950/60 dark:text-amber-300">
        {t('admin.content_status_hidden')}
      </span>
    )

  return (
    <div className="space-y-4">
      {/* Chuyển tab Bài viết / Bình luận & lọc trạng thái */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="inline-flex rounded-xl border border-slate-200 bg-white p-1 dark:border-slate-800 dark:bg-[#121826]">
          <button
            type="button"
            onClick={() => setTab('posts')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors ${
              tab === 'posts' ? 'bg-sky-500 text-white' : 'text-slate-600 dark:text-slate-300'
            }`}
          >
            <FileText className="h-3.5 w-3.5" />
            {t('admin.tab_posts')}
          </button>
          <button
            type="button"
            onClick={() => setTab('comments')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors ${
              tab === 'comments' ? 'bg-sky-500 text-white' : 'text-slate-600 dark:text-slate-300'
            }`}
          >
            <MessageSquare className="h-3.5 w-3.5" />
            {t('admin.tab_comments')}
          </button>
        </div>

        <select
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value as StatusFilter)}
          aria-label={t('admin.status')}
          className="h-9 rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-700 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-200"
        >
          <option value="">{t('admin.filter_all_status')}</option>
          <option value="Active">{t('admin.content_status_active')}</option>
          <option value="Hidden">{t('admin.content_status_hidden')}</option>
        </select>
      </div>

      {/* Tìm kiếm */}
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          setSearch(searchInput.trim())
        }}
      >
        <Input
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          placeholder={t('admin.content_search_placeholder')}
          aria-label={t('common.search')}
        />
        <Button type="submit" variant="outline" className="shrink-0 whitespace-nowrap">
          <Search className="h-4 w-4" />
          {t('common.search')}
        </Button>
      </form>

      {activeQuery.isLoading && (
        <div className="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Spinner className="h-5 w-5" />
          {t('common.loading')}
        </div>
      )}

      {activeQuery.isError && (
        <Alert variant="error">
          <p className="mb-2 font-medium">{t('common.error_title')}</p>
          <Button variant="outline" size="sm" onClick={() => void activeQuery.refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      )}

      {!activeQuery.isLoading &&
        !activeQuery.isError &&
        ((tab === 'posts' && posts.length === 0) || (tab === 'comments' && comments.length === 0)) && (
          <Card className="py-10 text-center text-sm text-slate-500">{t('admin.content_empty')}</Card>
        )}

      {/* Danh sách bài viết */}
      {tab === 'posts' && posts.length > 0 && (
        <div className="space-y-3">
          {posts.map((post) => (
            <Card key={post.id} className="space-y-3 p-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-bold text-slate-900 dark:text-slate-100">
                      {post.author.displayName}
                    </span>
                    <span className="text-xs text-slate-500">@{post.author.userName}</span>
                    {statusBadge(post.status)}
                    {post.reportCount > 0 && (
                      <span className="inline-flex items-center whitespace-nowrap rounded-full bg-rose-50 px-2 py-0.5 text-xs font-semibold text-rose-700 dark:bg-rose-950/60 dark:text-rose-300">
                        {t('admin.reports_badge', { count: post.reportCount })}
                      </span>
                    )}
                  </div>
                  <p className="mt-0.5 text-xs tabular-nums text-slate-400">
                    {new Date(post.createdAt).toLocaleString(locale)} · {post.visibility} ·{' '}
                    {t('admin.post_meta_counts', {
                      media: post.mediaCount,
                      likes: post.likeCount,
                      comments: post.commentCount,
                    })}
                  </p>
                </div>

                <div className="flex shrink-0 flex-wrap items-center gap-2">
                  {post.status === 'Active' ? (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() =>
                        setPendingAction({
                          kind: 'hide-post',
                          id: post.id,
                          preview: post.content || t('admin.no_text_media_only'),
                        })
                      }
                    >
                      <EyeOff className="h-3.5 w-3.5" />
                      {t('admin.hide_btn')}
                    </Button>
                  ) : (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() =>
                        setPendingAction({
                          kind: 'restore-post',
                          id: post.id,
                          preview: post.content || t('admin.no_text_media_only'),
                        })
                      }
                    >
                      <Eye className="h-3.5 w-3.5" />
                      {t('admin.restore_btn')}
                    </Button>
                  )}
                  <Button
                    size="sm"
                    variant="danger"
                    onClick={() =>
                      setPendingAction({
                        kind: 'delete-post',
                        id: post.id,
                        preview: post.content || t('admin.no_text_media_only'),
                      })
                    }
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                    {t('admin.delete_btn')}
                  </Button>
                </div>
              </div>

              <p className="whitespace-pre-wrap break-words rounded-xl bg-slate-50 p-3 text-sm text-slate-700 dark:bg-[#1A2234] dark:text-slate-200">
                {post.content || t('admin.no_text_media_only')}
              </p>
            </Card>
          ))}
        </div>
      )}

      {/* Danh sách bình luận */}
      {tab === 'comments' && comments.length > 0 && (
        <div className="space-y-3">
          {comments.map((comment) => (
            <Card key={comment.id} className="space-y-3 p-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-bold text-slate-900 dark:text-slate-100">
                      {comment.author.displayName}
                    </span>
                    <span className="text-xs text-slate-500">@{comment.author.userName}</span>
                    {statusBadge(comment.status)}
                    {comment.reportCount > 0 && (
                      <span className="inline-flex items-center whitespace-nowrap rounded-full bg-rose-50 px-2 py-0.5 text-xs font-semibold text-rose-700 dark:bg-rose-950/60 dark:text-rose-300">
                        {t('admin.reports_badge', { count: comment.reportCount })}
                      </span>
                    )}
                  </div>
                  <p className="mt-0.5 text-xs tabular-nums text-slate-400">
                    {new Date(comment.createdAt).toLocaleString(locale)} · Post #{comment.postId.slice(0, 8)}
                  </p>
                </div>

                <div className="flex shrink-0 flex-wrap items-center gap-2">
                  {comment.status === 'Active' ? (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() =>
                        setPendingAction({
                          kind: 'hide-comment',
                          id: comment.id,
                          preview: comment.content,
                        })
                      }
                    >
                      <EyeOff className="h-3.5 w-3.5" />
                      {t('admin.hide_btn')}
                    </Button>
                  ) : (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() =>
                        setPendingAction({
                          kind: 'restore-comment',
                          id: comment.id,
                          preview: comment.content,
                        })
                      }
                    >
                      <Eye className="h-3.5 w-3.5" />
                      {t('admin.restore_btn')}
                    </Button>
                  )}
                  <Button
                    size="sm"
                    variant="danger"
                    onClick={() =>
                      setPendingAction({
                        kind: 'delete-comment',
                        id: comment.id,
                        preview: comment.content,
                      })
                    }
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                    {t('admin.delete_btn')}
                  </Button>
                </div>
              </div>

              <p className="whitespace-pre-wrap break-words rounded-xl bg-slate-50 p-3 text-sm text-slate-700 dark:bg-[#1A2234] dark:text-slate-200">
                {comment.content}
              </p>
            </Card>
          ))}
        </div>
      )}

      {activeQuery.hasNextPage && (
        <div className="flex justify-center">
          <Button
            variant="outline"
            onClick={() => void activeQuery.fetchNextPage()}
            disabled={activeQuery.isFetchingNextPage}
          >
            {activeQuery.isFetchingNextPage ? t('admin.loading_more') : t('admin.load_more')}
          </Button>
        </div>
      )}

      {/* Modal nhập lý do ẩn/khôi phục/xóa */}
      {pendingAction && (
        <div
          role="dialog"
          aria-modal="true"
          className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4 backdrop-blur-xs"
        >
          <div className="w-full max-w-md space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
            <h3 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {t(`admin.action_title_${pendingAction.kind.replace('-', '_')}`)}
            </h3>
            <p className="line-clamp-3 rounded-xl bg-slate-50 p-3 text-xs text-slate-600 dark:bg-[#1A2234] dark:text-slate-300">
              {pendingAction.preview}
            </p>
            <div>
              <label
                htmlFor="moderationReason"
                className="mb-1.5 block text-xs font-semibold text-slate-700 dark:text-slate-300"
              >
                {t('admin.moderation_reason_label')}
              </label>
              <textarea
                id="moderationReason"
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                rows={3}
                maxLength={500}
                placeholder={t('admin.moderation_reason_placeholder')}
                className="w-full resize-none rounded-xl border border-slate-200 bg-white p-3 text-sm outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
              />
            </div>
            <div className="flex justify-end gap-2">
              <Button
                variant="outline"
                size="sm"
                onClick={() => {
                  setPendingAction(null)
                  setReason('')
                }}
              >
                {t('common.cancel')}
              </Button>
              <Button
                variant={pendingAction.kind.startsWith('delete') ? 'danger' : 'primary'}
                size="sm"
                disabled={actionMutation.isPending}
                onClick={() => actionMutation.mutate(pendingAction)}
              >
                {actionMutation.isPending ? t('common.saving') : t('admin.confirm')}
              </Button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
