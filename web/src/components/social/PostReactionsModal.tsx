import { useEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { ChevronDown, UserCheck, UserPlus, Users, X } from 'lucide-react'
import { friendshipsApi } from '../../api/friendships'
import { postsApi } from '../../api/posts'
import type { PostReactionCount, PostReactionType } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { useAuthStore } from '../../stores/authStore'
import { toast } from '../../stores/toastStore'
import { Avatar } from './Avatar'
import { Button } from '../ui/Button'
import { Alert, Spinner } from '../ui/Feedback'
import { formatCompactCount, POST_REACTION_MAP } from './postReactions'

type ReactionTab = 'All' | PostReactionType

/** Modal danh sách người đã thả cảm xúc trên một bài viết, có tab lọc và nút Thêm bạn bè. */
export function PostReactionsModal({
  postId,
  initialCounts,
  initialTotal,
  onClose,
}: {
  postId: string
  initialCounts?: PostReactionCount[]
  initialTotal: number
  onClose: () => void
}) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const currentUserId = useAuthStore((state) => state.user?.id)
  const [activeTab, setActiveTab] = useState<ReactionTab>('All')
  const [moreOpen, setMoreOpen] = useState(false)
  const [pendingUserIds, setPendingUserIds] = useState<Record<string, boolean>>({})
  const moreRef = useRef<HTMLDivElement | null>(null)

  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        if (moreOpen) {
          setMoreOpen(false)
        } else {
          onClose()
        }
      }
    }
    document.addEventListener('keydown', handleKeyDown)
    return () => document.removeEventListener('keydown', handleKeyDown)
  }, [moreOpen, onClose])

  useEffect(() => {
    if (!moreOpen) {
      return
    }
    const handlePointerDown = (event: MouseEvent) => {
      if (moreRef.current && !moreRef.current.contains(event.target as Node)) {
        setMoreOpen(false)
      }
    }
    document.addEventListener('mousedown', handlePointerDown)
    return () => document.removeEventListener('mousedown', handlePointerDown)
  }, [moreOpen])

  const reactionsQuery = useInfiniteQuery({
    queryKey: ['post-reactions', postId, activeTab],
    queryFn: ({ pageParam }) =>
      postsApi.reactions(postId, {
        type: activeTab === 'All' ? null : activeTab,
        cursor: pageParam ?? undefined,
        limit: 20,
      }),
    initialPageParam: null as string | null,
    getNextPageParam: (lastPage) => (lastPage.hasMore ? lastPage.nextCursor : null),
  })

  const firstPage = reactionsQuery.data?.pages[0]
  const counts = firstPage?.counts ?? initialCounts ?? []
  const totalCount = firstPage?.totalCount ?? initialTotal
  const items = useMemo(
    () => reactionsQuery.data?.pages.flatMap((page) => page.items) ?? [],
    [reactionsQuery.data],
  )

  const primaryTabs = counts.slice(0, 3)
  const overflowTabs = counts.slice(3)
  const activeInOverflow = overflowTabs.some((entry) => entry.type === activeTab)

  const addFriendMutation = useMutation({
    mutationFn: (targetUserId: string) => friendshipsApi.sendRequest(targetUserId),
    onSuccess: (_data, targetUserId) => {
      setPendingUserIds((prev) => ({ ...prev, [targetUserId]: true }))
      toast.success(t('social.request_sent'))
      queryClient.invalidateQueries({ queryKey: ['post-reactions', postId] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4 backdrop-blur-[1px]"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) {
          onClose()
        }
      }}
    >
      <div
        role="dialog"
        aria-modal="true"
        aria-label={t('social.reactions_title')}
        className="flex max-h-[82vh] w-full max-w-lg flex-col overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-2xl dark:border-slate-700/80 dark:bg-[#1E2330]"
      >
        <div className="flex items-center border-b border-slate-200 px-3 dark:border-slate-700/80">
          <div className="flex min-w-0 flex-1 items-center gap-0.5 overflow-x-auto">
            <button
              type="button"
              onClick={() => {
                setActiveTab('All')
                setMoreOpen(false)
              }}
              className={`relative shrink-0 px-3 py-3 text-sm font-semibold transition-colors ${
                activeTab === 'All'
                  ? 'text-sky-600 dark:text-sky-400'
                  : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-white/5'
              }`}
            >
              {t('social.reactions_all')}
              {totalCount > 0 && (
                <span className="ml-1.5 text-xs font-medium opacity-80">
                  {formatCompactCount(totalCount, i18n.language)}
                </span>
              )}
              {activeTab === 'All' && (
                <span className="absolute inset-x-0 bottom-0 h-[3px] rounded-t-full bg-sky-500" />
              )}
            </button>

            {primaryTabs.map((entry) => {
              const meta = POST_REACTION_MAP[entry.type]
              const selected = activeTab === entry.type
              return (
                <button
                  key={entry.type}
                  type="button"
                  onClick={() => {
                    setActiveTab(entry.type)
                    setMoreOpen(false)
                  }}
                  title={t(meta.labelKey)}
                  className={`relative flex shrink-0 items-center gap-1.5 px-3 py-3 text-sm font-semibold transition-colors ${
                    selected
                      ? meta.textColorClass
                      : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-white/5'
                  }`}
                >
                  <span
                    className={`flex h-5 w-5 items-center justify-center rounded-full text-xs leading-none ${meta.badgeBgClass}`}
                  >
                    {meta.emoji}
                  </span>
                  <span>{formatCompactCount(entry.count, i18n.language)}</span>
                  {selected && (
                    <span className="absolute inset-x-0 bottom-0 h-[3px] rounded-t-full bg-sky-500" />
                  )}
                </button>
              )
            })}

            {overflowTabs.length > 0 && (
              <div ref={moreRef} className="relative shrink-0">
                <button
                  type="button"
                  onClick={() => setMoreOpen((value) => !value)}
                  className={`relative flex items-center gap-1 px-3 py-3 text-sm font-semibold transition-colors ${
                    activeInOverflow
                      ? 'text-sky-600 dark:text-sky-400'
                      : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-white/5'
                  }`}
                >
                  <span>
                    {activeInOverflow && activeTab !== 'All'
                      ? `${POST_REACTION_MAP[activeTab].emoji} ${formatCompactCount(
                          overflowTabs.find((entry) => entry.type === activeTab)?.count ?? 0,
                          i18n.language,
                        )}`
                      : t('social.reactions_more')}
                  </span>
                  <ChevronDown className="h-3.5 w-3.5" />
                  {activeInOverflow && (
                    <span className="absolute inset-x-0 bottom-0 h-[3px] rounded-t-full bg-sky-500" />
                  )}
                </button>
                {moreOpen && (
                  <div className="absolute left-0 top-full z-20 mt-1 min-w-[148px] rounded-xl border border-slate-200 bg-white p-1 shadow-xl dark:border-slate-700 dark:bg-[#252B3B]">
                    {overflowTabs.map((entry) => {
                      const meta = POST_REACTION_MAP[entry.type]
                      return (
                        <button
                          key={entry.type}
                          type="button"
                          onClick={() => {
                            setActiveTab(entry.type)
                            setMoreOpen(false)
                          }}
                          className="flex w-full items-center gap-2 rounded-lg px-2.5 py-2 text-left text-sm font-medium text-slate-700 transition-colors hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-white/10"
                        >
                          <span
                            className={`flex h-5 w-5 items-center justify-center rounded-full text-xs leading-none ${meta.badgeBgClass}`}
                          >
                            {meta.emoji}
                          </span>
                          <span className="flex-1">{t(meta.labelKey)}</span>
                          <span className="text-xs text-slate-500 dark:text-slate-400">
                            {formatCompactCount(entry.count, i18n.language)}
                          </span>
                        </button>
                      )
                    })}
                  </div>
                )}
              </div>
            )}
          </div>

          <button
            type="button"
            onClick={onClose}
            aria-label={t('common.close')}
            className="ml-2 flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-slate-100 text-slate-600 transition-colors hover:bg-slate-200 dark:bg-white/10 dark:text-slate-300 dark:hover:bg-white/15"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <div className="flex-1 overflow-y-auto px-4 py-3">
          {reactionsQuery.isLoading ? (
            <div className="flex items-center justify-center gap-2 py-10 text-sm text-slate-500 dark:text-slate-400">
              <Spinner /> {t('social.loading')}
            </div>
          ) : reactionsQuery.isError ? (
            <div className="space-y-3 py-4">
              <Alert variant="error">{t('common.error')}</Alert>
              <div className="flex justify-center">
                <Button variant="outline" size="sm" onClick={() => reactionsQuery.refetch()}>
                  {t('common.retry')}
                </Button>
              </div>
            </div>
          ) : items.length === 0 ? (
            <p className="py-10 text-center text-sm text-slate-500 dark:text-slate-400">
              {t('social.reactions_empty')}
            </p>
          ) : (
            <ul className="space-y-2.5">
              {items.map((item) => {
                const meta = POST_REACTION_MAP[item.reactionType]
                const isSelf = item.user.id === currentUserId
                const relation = pendingUserIds[item.user.id]
                  ? 'OutgoingPending'
                  : item.user.relationship.friendship

                return (
                  <li key={`${item.user.id}-${item.reactionType}`} className="flex items-center gap-3">
                    <Link
                      to={`/users/${item.user.id}`}
                      onClick={onClose}
                      className="relative shrink-0"
                    >
                      <Avatar name={item.user.displayName} url={item.user.avatarUrl} size="md" />
                      <span
                        title={t(meta.labelKey)}
                        className={`absolute -bottom-0.5 -right-0.5 flex h-[18px] w-[18px] items-center justify-center rounded-full text-[10px] leading-none ring-2 ring-white dark:ring-[#1E2330] ${meta.badgeBgClass}`}
                      >
                        {meta.emoji}
                      </span>
                    </Link>

                    <div className="min-w-0 flex-1">
                      <Link
                        to={`/users/${item.user.id}`}
                        onClick={onClose}
                        className="block truncate text-sm font-semibold text-slate-800 transition-colors hover:text-sky-600 hover:underline dark:text-slate-100 dark:hover:text-sky-400"
                      >
                        {item.user.displayName}
                      </Link>
                      <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                        @{item.user.userName}
                      </p>
                    </div>

                    {!isSelf && (
                      <div className="shrink-0">
                        {relation === 'None' && (
                          <button
                            type="button"
                            disabled={addFriendMutation.isPending}
                            onClick={() => addFriendMutation.mutate(item.user.id)}
                            className="inline-flex items-center gap-1.5 rounded-lg bg-slate-100 px-3 py-1.5 text-xs font-semibold text-slate-800 transition-colors hover:bg-slate-200 disabled:opacity-60 dark:bg-white/10 dark:text-slate-100 dark:hover:bg-white/15"
                          >
                            <UserPlus className="h-3.5 w-3.5" />
                            <span>{t('social.friend_add')}</span>
                          </button>
                        )}
                        {relation === 'OutgoingPending' && (
                          <span className="inline-flex items-center gap-1.5 rounded-lg bg-slate-100 px-3 py-1.5 text-xs font-medium text-slate-500 dark:bg-white/5 dark:text-slate-400">
                            <UserCheck className="h-3.5 w-3.5" />
                            <span>{t('social.friend_pending_out')}</span>
                          </span>
                        )}
                        {relation === 'IncomingPending' && (
                          <Link
                            to={`/users/${item.user.id}`}
                            onClick={onClose}
                            className="inline-flex items-center gap-1.5 rounded-lg bg-sky-50 px-3 py-1.5 text-xs font-semibold text-sky-600 transition-colors hover:bg-sky-100 dark:bg-sky-500/15 dark:text-sky-300 dark:hover:bg-sky-500/25"
                          >
                            <UserPlus className="h-3.5 w-3.5" />
                            <span>{t('social.friend_accept')}</span>
                          </Link>
                        )}
                        {relation === 'Friends' && (
                          <span className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-50 px-3 py-1.5 text-xs font-medium text-emerald-700 dark:bg-emerald-500/10 dark:text-emerald-300">
                            <Users className="h-3.5 w-3.5" />
                            <span>{t('social.friends')}</span>
                          </span>
                        )}
                      </div>
                    )}
                  </li>
                )
              })}
            </ul>
          )}

          {reactionsQuery.hasNextPage && (
            <div className="mt-4 flex justify-center">
              <Button
                variant="outline"
                size="sm"
                onClick={() => reactionsQuery.fetchNextPage()}
                disabled={reactionsQuery.isFetchingNextPage}
              >
                {reactionsQuery.isFetchingNextPage ? t('social.loading') : t('social.load_more')}
              </Button>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
