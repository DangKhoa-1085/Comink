import { useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate } from 'react-router-dom'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Bell,
  BellOff,
  Check,
  ChevronDown,
  ChevronRight,
  EyeOff,
  Lock,
  Mail,
  MailOpen,
  MessagesSquare,
  MoreHorizontal,
  Pin,
  PinOff,
  Plus,
  Search,
  Tag,
  Trash2,
  Users,
  X,
} from 'lucide-react'
import {
  conversationsApi,
  type ConversationCategory,
  type ConversationSummary,
  type MuteDuration,
} from '../../api/conversations'
import { CONVERSATION_CATEGORIES, getCategoryMeta } from '../../lib/conversationCategories'
import { Avatar } from '../social/Avatar'
import { CreateGroupDialog } from '../social/CreateGroupDialog'
import {
  DeleteConversationConfirmModal,
  HiddenConversationsModal,
  HiddenPinSetupModal,
} from './HiddenChatModals'
import { MessageSearchPanel } from './MessageSearchPanel'
import { PresenceDot } from './PresenceDot'
import { Button } from '../ui/Button'
import { Alert, Skeleton } from '../ui/Feedback'
import { useInfiniteScroll } from '../../hooks/useInfiniteScroll'
import { formatCallMessage } from '../../lib/callFormat'
import { timeAgo } from '../../lib/format'
import { useDecryptedMessage } from '../../hooks/useE2eeDecryption'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { cn } from '../../lib/utils'
import { toast } from '../../stores/toastStore'

type ConversationFilter = 'all' | 'unread' | 'groups'

interface ConversationMenuState {
  conversation: ConversationSummary
  displayName: string
  top: number
  left: number
  submenu: 'category' | 'mute' | null
}

const MUTE_OPTIONS: { duration: MuteDuration; labelKey: string }[] = [
  { duration: 'OneHour', labelKey: 'chat.mute_1h' },
  { duration: 'EightHours', labelKey: 'chat.mute_8h' },
  { duration: 'OneWeek', labelKey: 'chat.mute_1w' },
  { duration: 'Forever', labelKey: 'chat.mute_forever' },
]

/** Icon thẻ tag mũi tên có màu dùng cho bộ lọc và từng dòng hội thoại. */
function CategoryTagIcon({ className }: { className?: string }) {
  return (
    <svg
      className={cn('h-4 w-4 shrink-0', className)}
      viewBox="0 0 24 24"
      fill="currentColor"
      aria-hidden="true"
    >
      <path d="M3 6.5C3 5.12 4.12 4 5.5 4h9.55c.78 0 1.52.36 2 .98l3.7 4.7a2.5 2.5 0 0 1 0 3.04l-3.7 4.7c-.48.62-1.22.98-2 .98H5.5A2.5 2.5 0 0 1 3 15.9V6.5Z" />
    </svg>
  )
}

interface ConversationListPanelProps {
  /** Hội thoại đang mở để tô sáng trên Desktop Split-Pane. */
  activeConversationId?: string
  className?: string
}

/**
 * Cột danh sách hội thoại (1–1 và nhóm) dùng chung cho cả `/messages` và Split-Pane ở `/messages/:id`.
 */
export function ConversationListPanel({
  activeConversationId,
  className,
}: ConversationListPanelProps) {
  const { t, i18n } = useTranslation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const [creatingGroup, setCreatingGroup] = useState(false)
  const [searchingMessages, setSearchingMessages] = useState(false)
  const [filter, setFilter] = useState<ConversationFilter>('all')
  const [selectedCategories, setSelectedCategories] = useState<ConversationCategory[]>([])
  const [categoryMenuPos, setCategoryMenuPos] = useState<{ top: number; left: number } | null>(null)
  const [openMenu, setOpenMenu] = useState<ConversationMenuState | null>(null)
  const [pinSetupTarget, setPinSetupTarget] = useState<{ id: string; name: string } | null>(null)
  const [showHiddenModal, setShowHiddenModal] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<{ id: string; name: string } | null>(null)

  const menuPortalRef = useRef<HTMLDivElement | null>(null)
  const categoryPopoverRef = useRef<HTMLDivElement | null>(null)

  const singleCategory = selectedCategories.length === 1 ? selectedCategories[0] : null

  const conversationsQuery = useInfiniteQuery({
    queryKey: singleCategory ? ['conversations', singleCategory] : ['conversations'],
    queryFn: ({ pageParam }) => conversationsApi.list(pageParam, 20, singleCategory),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => (last.hasMore && last.nextCursor ? last.nextCursor : undefined),
  })

  const hiddenStatusQuery = useQuery({
    queryKey: ['conversations', 'hidden-status'],
    queryFn: () => conversationsApi.hiddenStatus(),
  })

  const sentinelRef = useInfiniteScroll(
    () => {
      if (conversationsQuery.hasNextPage && !conversationsQuery.isFetchingNextPage) {
        void conversationsQuery.fetchNextPage()
      }
    },
    Boolean(conversationsQuery.hasNextPage),
  )

  useEffect(() => {
    if (!openMenu && !categoryMenuPos) return
    const handlePointerDown = (event: PointerEvent) => {
      const target = event.target as HTMLElement | null
      if (
        openMenu &&
        !menuPortalRef.current?.contains(target) &&
        !target?.closest('[data-conv-menu-trigger="true"]')
      ) {
        setOpenMenu(null)
      }
      if (
        categoryMenuPos &&
        !categoryPopoverRef.current?.contains(target) &&
        !target?.closest('[data-category-filter-trigger="true"]')
      ) {
        setCategoryMenuPos(null)
      }
    }
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpenMenu(null)
        setCategoryMenuPos(null)
      }
    }
    document.addEventListener('pointerdown', handlePointerDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('pointerdown', handlePointerDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [openMenu, categoryMenuPos])

  const handleApiError = (error: unknown) => {
    const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
    toast.error(translateErrorCode(t, code))
  }

  const invalidateConversationQueries = (conversationId?: string) => {
    void queryClient.invalidateQueries({ queryKey: ['conversations'] })
    if (conversationId) {
      void queryClient.invalidateQueries({ queryKey: ['conversation', conversationId] })
    }
  }

  const pinMutation = useMutation({
    mutationFn: ({ id, isPinned }: { id: string; isPinned: boolean }) =>
      conversationsApi.setPin(id, isPinned),
    onSuccess: (pref) => {
      toast.success(pref.isPinned ? t('chat.actions.pinned_success') : t('chat.actions.unpinned_success'))
      invalidateConversationQueries(pref.conversationId)
    },
    onError: handleApiError,
  })

  const categoryMutation = useMutation({
    mutationFn: ({ id, category }: { id: string; category: ConversationCategory | null }) =>
      conversationsApi.setCategory(id, category),
    onSuccess: (pref) => {
      toast.success(
        pref.category ? t('chat.actions.category_updated') : t('chat.actions.category_cleared'),
      )
      invalidateConversationQueries(pref.conversationId)
    },
    onError: handleApiError,
  })

  const unreadMutation = useMutation({
    mutationFn: ({ id, isUnread }: { id: string; isUnread: boolean }) =>
      conversationsApi.setUnread(id, isUnread),
    onSuccess: (pref) => {
      toast.success(
        pref.isMarkedUnread ? t('chat.actions.marked_unread') : t('chat.actions.marked_read'),
      )
      invalidateConversationQueries(pref.conversationId)
    },
    onError: handleApiError,
  })

  const muteMutation = useMutation({
    mutationFn: ({ id, duration }: { id: string; duration: MuteDuration }) =>
      conversationsApi.mute(id, duration),
    onSuccess: (_, variables) => {
      toast.success(t('chat.actions.muted_success'))
      invalidateConversationQueries(variables.id)
    },
    onError: handleApiError,
  })

  const hideMutation = useMutation({
    mutationFn: ({ id }: { id: string }) => conversationsApi.setHidden(id, true),
    onSuccess: (pref) => {
      toast.success(t('chat.actions.hidden_success'))
      invalidateConversationQueries(pref.conversationId)
      if (pref.conversationId === activeConversationId) {
        navigate('/messages', { replace: true })
      }
    },
    onError: (error, variables) => {
      if (error instanceof ApiError && error.code === 'HIDDEN_CHAT_PIN_REQUIRED') {
        const target = allItems.find((c) => c.id === variables.id)
        const fallbackName = target?.type === 'Group'
          ? (target.title || t('chat.group'))
          : (target?.peer?.displayName || target?.peer?.userName || t('chat.title'))
        setPinSetupTarget({ id: variables.id, name: fallbackName })
        return
      }
      handleApiError(error)
    },
  })

  const deleteForMeMutation = useMutation({
    mutationFn: (id: string) => conversationsApi.deleteForMe(id),
    onSuccess: (_, id) => {
      toast.success(t('chat.actions.deleted_success'))
      setDeleteTarget(null)
      invalidateConversationQueries(id)
      if (id === activeConversationId) {
        navigate('/messages', { replace: true })
      }
    },
    onError: handleApiError,
  })

  const allItems = conversationsQuery.data?.pages.flatMap((page) => page.items) ?? []
  const items = allItems.filter((item) => {
    if (filter === 'unread' && item.unreadCount === 0 && !item.isMarkedUnread) return false
    if (filter === 'groups' && item.type !== 'Group') return false
    if (
      selectedCategories.length > 0 &&
      (!item.category || !selectedCategories.includes(item.category))
    ) {
      return false
    }
    return true
  })

  const toggleCategoryMenu = (buttonEl: HTMLButtonElement) => {
    if (categoryMenuPos) {
      setCategoryMenuPos(null)
      return
    }
    const rect = buttonEl.getBoundingClientRect()
    const menuWidth = 232
    const left = Math.max(8, Math.min(rect.right - menuWidth, window.innerWidth - menuWidth - 8))
    const top = Math.min(rect.bottom + 6, Math.max(8, window.innerHeight - 280))
    setCategoryMenuPos({ top, left })
  }

  const toggleFilterCategory = (category: ConversationCategory) => {
    setSelectedCategories((prev) =>
      prev.includes(category) ? prev.filter((item) => item !== category) : [...prev, category],
    )
  }

  const filters: { id: ConversationFilter; label: string }[] = [
    { id: 'all', label: t('chat.filter_all') },
    { id: 'unread', label: t('chat.filter_unread') },
    { id: 'groups', label: t('chat.filter_groups') },
  ]

  const openMenuForConversation = (
    buttonEl: HTMLButtonElement,
    conversation: ConversationSummary,
    displayName: string,
  ) => {
    if (openMenu?.conversation.id === conversation.id) {
      setOpenMenu(null)
      return
    }
    const rect = buttonEl.getBoundingClientRect()
    const menuWidth = 224
    const estimatedHeight = 276
    const left = Math.max(8, Math.min(rect.right - menuWidth, window.innerWidth - menuWidth - 8))
    const top =
      rect.bottom + 6 + estimatedHeight > window.innerHeight
        ? Math.max(8, window.innerHeight - estimatedHeight - 8)
        : rect.bottom + 6

    setOpenMenu({
      conversation,
      displayName,
      top,
      left,
      submenu: null,
    })
  }

  const hiddenCount = hiddenStatusQuery.data?.hiddenCount ?? 0
  const hasPin = hiddenStatusQuery.data?.hasPin ?? false

  return (
    <section
      className={cn(
        'flex h-full min-h-0 flex-col overflow-hidden bg-white dark:bg-[#121826]',
        className,
      )}
    >
      <div className="space-y-2.5 border-b border-slate-200/80 px-3.5 pt-3.5 pb-0 dark:border-slate-800">
        <div className="flex items-center justify-between gap-2">
          <h1 className="flex shrink-0 items-center gap-1.5 whitespace-nowrap text-base font-bold text-slate-900 dark:text-slate-100">
            <MessagesSquare className="h-5 w-5 shrink-0 text-sky-600 dark:text-sky-400" />
            <span>{t('chat.title')}</span>
          </h1>
          <div className="flex shrink-0 items-center gap-1">
            <Button
              variant="outline"
              size="sm"
              onClick={() => setShowHiddenModal(true)}
              title={t('chat.hidden.open_btn')}
              aria-label={t('chat.hidden.open_btn')}
              className="relative px-2"
            >
              <Lock className="h-4 w-4" />
              {hiddenCount > 0 && (
                <span className="ml-0.5 rounded-full bg-sky-600 px-1.5 py-0.2 text-[10px] font-bold text-white dark:bg-sky-500">
                  {hiddenCount}
                </span>
              )}
            </Button>
            <Button
              variant="outline"
              size="sm"
              onClick={() => setSearchingMessages(true)}
              title={t('chat.search_all_messages')}
              aria-label={t('chat.search_all_messages')}
              className="px-2"
            >
              <Search className="h-4 w-4" />
            </Button>
            <Button
              size="sm"
              onClick={() => setCreatingGroup(true)}
              className="gap-1 whitespace-nowrap px-2.5"
            >
              <Plus className="h-4 w-4 shrink-0" />
              <span>{t('chat.create_group')}</span>
            </Button>
          </div>
        </div>

        {/* Thanh lọc gộp 1 hàng: 3 tab gạch chân bên trái + dropdown Phân loại bên phải */}
        <div className="flex items-center justify-between gap-2">
          <div className="flex min-w-0 items-center gap-3.5 overflow-x-auto whitespace-nowrap [scrollbar-width:none]">
            {filters.map((item) => {
              const active = filter === item.id
              return (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => setFilter(item.id)}
                  className={cn(
                    'relative shrink-0 pb-2.5 pt-1 text-xs font-semibold transition-colors',
                    active
                      ? 'text-sky-600 dark:text-sky-400'
                      : 'text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200',
                  )}
                >
                  <span>{item.label}</span>
                  {active && (
                    <span className="absolute inset-x-0 bottom-0 h-0.5 rounded-full bg-sky-600 dark:bg-sky-400" />
                  )}
                </button>
              )
            })}
          </div>

          <div className="pb-1.5">
            {selectedCategories.length === 0 ? (
              <button
                type="button"
                data-category-filter-trigger="true"
                onClick={(e) => toggleCategoryMenu(e.currentTarget)}
                aria-expanded={Boolean(categoryMenuPos)}
                className="inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full border border-slate-200 bg-slate-50 px-2.5 py-1 text-xs font-semibold text-slate-700 transition-colors hover:bg-slate-100 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200 dark:hover:bg-slate-800"
              >
                <span>{t('chat.categories.filter_button')}</span>
                <ChevronDown
                  className={cn(
                    'h-3.5 w-3.5 text-slate-400 transition-transform',
                    categoryMenuPos && 'rotate-180',
                  )}
                />
              </button>
            ) : (
              <div className="inline-flex shrink-0 items-center rounded-full border border-sky-600 bg-sky-600 text-white dark:border-sky-500 dark:bg-sky-500">
                <button
                  type="button"
                  data-category-filter-trigger="true"
                  onClick={(e) => toggleCategoryMenu(e.currentTarget)}
                  aria-expanded={Boolean(categoryMenuPos)}
                  className="inline-flex items-center gap-1.5 whitespace-nowrap py-1 pl-2.5 pr-1 text-xs font-semibold"
                >
                  {selectedCategories.length === 1 ? (
                    <>
                      <CategoryTagIcon className="h-3.5 w-3.5 text-white" />
                      <span>
                        {t(
                          getCategoryMeta(selectedCategories[0])?.labelKey ??
                            'chat.categories.filter_button',
                        )}
                      </span>
                    </>
                  ) : (
                    <span>
                      {t('chat.categories.filter_button')} ({selectedCategories.length})
                    </span>
                  )}
                </button>
                <button
                  type="button"
                  onClick={() => setSelectedCategories([])}
                  title={t('chat.categories.clear_filter')}
                  aria-label={t('chat.categories.clear_filter')}
                  className="mr-1 inline-flex h-4 w-4 items-center justify-center rounded-full hover:bg-black/20"
                >
                  <X className="h-3 w-3" />
                </button>
              </div>
            )}
          </div>
        </div>
      </div>

      <div className="min-h-0 flex-1 overflow-y-auto p-2">
        {conversationsQuery.isLoading ? (
          <div className="space-y-2 p-2">
            {[1, 2, 3, 4].map((item) => (
              <div key={item} className="flex items-center gap-3 rounded-xl p-2">
                <Skeleton className="h-11 w-11 rounded-full" />
                <div className="flex-1 space-y-1.5">
                  <Skeleton className="h-3.5 w-28" />
                  <Skeleton className="h-3 w-44" />
                </div>
              </div>
            ))}
          </div>
        ) : conversationsQuery.isError ? (
          <div className="p-2">
            <Alert variant="error">
              <p className="mb-2">{t('chat.error')}</p>
              <button
                type="button"
                className="font-semibold underline"
                onClick={() => void conversationsQuery.refetch()}
              >
                {t('common.retry')}
              </button>
            </Alert>
          </div>
        ) : items.length === 0 ? (
          <p className="m-2 rounded-2xl border border-dashed border-slate-300 p-8 text-center text-xs leading-relaxed text-slate-500 dark:border-slate-700 dark:text-slate-400">
            {t('chat.empty_list')}
          </p>
        ) : (
          <ul className="space-y-1">
            {items.map((conversation) => {
              const isGroup = conversation.type === 'Group'
              const isSelected = conversation.id === activeConversationId
              const isUnread =
                conversation.unreadCount > 0 || Boolean(conversation.isMarkedUnread)
              const categoryMeta = getCategoryMeta(conversation.category)
              const displayName = isGroup
                ? conversation.title || t('chat.group')
                : conversation.peer?.displayName || conversation.peer?.userName || t('chat.title')

              const menuOpenHere = openMenu?.conversation.id === conversation.id

              return (
                <li key={conversation.id} className="group relative">
                  <Link
                    to={`/messages/${conversation.id}`}
                    className={cn(
                      'flex items-center gap-3 rounded-xl p-2.5 pr-9 transition-colors',
                      isSelected
                        ? 'bg-sky-50 dark:bg-sky-500/15'
                        : 'hover:bg-slate-100/80 dark:hover:bg-[#1A2234]',
                    )}
                  >
                    {isGroup ? (
                      conversation.avatarUrl ? (
                        <Avatar name={displayName} url={conversation.avatarUrl} size="md" />
                      ) : (
                        <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-sky-100 text-sky-700 dark:bg-sky-500/20 dark:text-sky-300">
                          <Users className="h-5 w-5" />
                        </span>
                      )
                    ) : (
                      <span className="relative shrink-0">
                        <Avatar
                          name={displayName}
                          url={conversation.peer?.avatarUrl ?? null}
                          size="md"
                        />
                        {conversation.peer && (
                          <PresenceDot
                            online={conversation.peer.isOnline}
                            label={
                              conversation.peer.isOnline ? t('chat.online') : t('chat.offline')
                            }
                            className="absolute -bottom-0.5 -right-0.5"
                          />
                        )}
                      </span>
                    )}

                    <div className="min-w-0 flex-1">
                      <div className="flex items-center justify-between gap-2">
                        <p
                          className={cn(
                            'flex min-w-0 items-center gap-1 truncate text-sm',
                            isUnread ? 'font-bold' : 'font-semibold',
                            isSelected
                              ? 'text-sky-700 dark:text-sky-300'
                              : isUnread
                                ? 'text-slate-950 dark:text-white'
                                : 'text-slate-800 dark:text-slate-100',
                          )}
                        >
                          {conversation.isPinned && (
                            <Pin
                              className="h-3.5 w-3.5 shrink-0 rotate-45 text-sky-600 dark:text-sky-400"
                              aria-label={t('chat.actions.pin')}
                            />
                          )}
                          <span className="truncate">{displayName}</span>
                          {conversation.isMuted && (
                            <BellOff
                              className="h-3 w-3 shrink-0 text-slate-400"
                              aria-label={t('chat.muted')}
                            />
                          )}
                        </p>
                        {conversation.lastMessage && (
                          <span className="shrink-0 text-xs text-slate-400">
                            {timeAgo(conversation.lastMessage.createdAt, i18n.language)}
                          </span>
                        )}
                      </div>

                      <div className="mt-0.5 flex items-center justify-between gap-2">
                        <div className="flex min-w-0 flex-1 items-center gap-1.5">
                          {categoryMeta && (
                            <span title={t(categoryMeta.labelKey)} className="inline-flex shrink-0">
                              <CategoryTagIcon
                                className={cn('h-3.5 w-3.5', categoryMeta.iconColorClass)}
                              />
                            </span>
                          )}
                          <ConversationLastMessagePreview
                            conversation={conversation}
                            isUnread={isUnread}
                          />
                        </div>

                        {conversation.unreadCount > 0 ? (
                          <span
                            className="shrink-0 rounded-full bg-sky-600 px-2 py-0.5 text-[11px] font-bold text-white dark:bg-sky-500"
                            aria-label={t('chat.unread_count', {
                              count: conversation.unreadCount,
                            })}
                          >
                            {conversation.unreadCount > 99 ? '99+' : conversation.unreadCount}
                          </span>
                        ) : (
                          conversation.isMarkedUnread && (
                            <span
                              className="h-2.5 w-2.5 shrink-0 rounded-full bg-sky-600 dark:bg-sky-400"
                              title={t('chat.actions.marked_unread')}
                              aria-label={t('chat.actions.marked_unread')}
                            />
                          )
                        )}
                      </div>
                    </div>
                  </Link>

                  <button
                    type="button"
                    data-conv-menu-trigger="true"
                    onClick={(e) => {
                      e.preventDefault()
                      e.stopPropagation()
                      openMenuForConversation(e.currentTarget, conversation, displayName)
                    }}
                    aria-label={t('chat.actions.menu_label')}
                    aria-expanded={menuOpenHere}
                    className={cn(
                      'absolute right-2 top-2 rounded-lg p-1 text-slate-500 transition-opacity hover:bg-slate-200/80 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-slate-700 dark:hover:text-slate-100',
                      menuOpenHere
                        ? 'bg-slate-200/90 text-slate-900 opacity-100 dark:bg-slate-700 dark:text-slate-100'
                        : 'opacity-75 md:opacity-0 md:group-hover:opacity-100 focus:opacity-100',
                    )}
                  >
                    <MoreHorizontal className="h-4 w-4" />
                  </button>
                </li>
              )
            })}
          </ul>
        )}
        <div ref={sentinelRef} className="h-4" />
      </div>

      {openMenu &&
        createPortal(
          <div
            ref={menuPortalRef}
            style={{ top: openMenu.top, left: openMenu.left }}
            className="fixed z-50 w-56 rounded-xl border border-slate-200 bg-white p-1.5 shadow-xl dark:border-slate-700 dark:bg-[#1B2232]"
            role="menu"
          >
            {/* 1. Ghim / Bỏ ghim */}
            <button
              type="button"
              onClick={() => {
                pinMutation.mutate({
                  id: openMenu.conversation.id,
                  isPinned: !openMenu.conversation.isPinned,
                })
                setOpenMenu(null)
              }}
              className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
            >
              {openMenu.conversation.isPinned ? (
                <>
                  <PinOff className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.unpin')}</span>
                </>
              ) : (
                <>
                  <Pin className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.pin')}</span>
                </>
              )}
            </button>

            {/* 2. Phân loại */}
            <div>
              <button
                type="button"
                onClick={() =>
                  setOpenMenu((prev) =>
                    prev
                      ? { ...prev, submenu: prev.submenu === 'category' ? null : 'category' }
                      : null,
                  )
                }
                className="flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
              >
                <span className="flex items-center gap-2.5">
                  <Tag className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.category')}</span>
                </span>
                <ChevronRight
                  className={cn(
                    'h-3.5 w-3.5 text-slate-400 transition-transform',
                    openMenu.submenu === 'category' && 'rotate-90',
                  )}
                />
              </button>

              {openMenu.submenu === 'category' && (
                <div className="my-1 space-y-0.5 rounded-lg bg-slate-50 p-1 dark:bg-[#121826]">
                  {CONVERSATION_CATEGORIES.map((category) => {
                    const selected = openMenu.conversation.category === category.id
                    return (
                      <button
                        key={category.id}
                        type="button"
                        onClick={() => {
                          categoryMutation.mutate({
                            id: openMenu.conversation.id,
                            category: selected ? null : category.id,
                          })
                          setOpenMenu(null)
                        }}
                        className="flex w-full items-center justify-between rounded-md px-2 py-1.5 text-left text-xs text-slate-700 hover:bg-slate-200/70 dark:text-slate-200 dark:hover:bg-slate-800"
                      >
                        <span className="flex items-center gap-2">
                          <CategoryTagIcon
                            className={cn('h-3.5 w-3.5', category.iconColorClass)}
                          />
                          <span>{t(category.labelKey)}</span>
                        </span>
                        {selected && <Check className="h-3.5 w-3.5 text-sky-600 dark:text-sky-400" />}
                      </button>
                    )
                  })}
                  {openMenu.conversation.category && (
                    <button
                      type="button"
                      onClick={() => {
                        categoryMutation.mutate({ id: openMenu.conversation.id, category: null })
                        setOpenMenu(null)
                      }}
                      className="w-full rounded-md px-2 py-1.5 text-left text-xs text-slate-500 hover:bg-slate-200/70 dark:text-slate-400 dark:hover:bg-slate-800"
                    >
                      {t('chat.categories.clear')}
                    </button>
                  )}
                </div>
              )}
            </div>

            {/* 3. Đánh dấu chưa đọc / đã đọc */}
            <button
              type="button"
              onClick={() => {
                const currentlyUnread =
                  openMenu.conversation.unreadCount > 0 ||
                  Boolean(openMenu.conversation.isMarkedUnread)
                unreadMutation.mutate({
                  id: openMenu.conversation.id,
                  isUnread: !currentlyUnread,
                })
                setOpenMenu(null)
              }}
              className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
            >
              {openMenu.conversation.unreadCount > 0 || openMenu.conversation.isMarkedUnread ? (
                <>
                  <MailOpen className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.mark_read')}</span>
                </>
              ) : (
                <>
                  <Mail className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.mark_unread')}</span>
                </>
              )}
            </button>

            <div className="my-1 border-t border-slate-100 dark:border-slate-700/70" />

            {/* 4. Tắt thông báo */}
            <div>
              <button
                type="button"
                onClick={() =>
                  setOpenMenu((prev) =>
                    prev ? { ...prev, submenu: prev.submenu === 'mute' ? null : 'mute' } : null,
                  )
                }
                className="flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
              >
                <span className="flex items-center gap-2.5">
                  <BellOff className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
                  <span>{t('chat.actions.mute')}</span>
                </span>
                <ChevronRight
                  className={cn(
                    'h-3.5 w-3.5 text-slate-400 transition-transform',
                    openMenu.submenu === 'mute' && 'rotate-90',
                  )}
                />
              </button>

              {openMenu.submenu === 'mute' && (
                <div className="my-1 space-y-0.5 rounded-lg bg-slate-50 p-1 dark:bg-[#121826]">
                  {openMenu.conversation.isMuted && (
                    <button
                      type="button"
                      onClick={() => {
                        muteMutation.mutate({ id: openMenu.conversation.id, duration: 'Off' })
                        setOpenMenu(null)
                      }}
                      className="flex w-full items-center gap-2 rounded-md px-2 py-1.5 text-left text-xs font-medium text-sky-600 hover:bg-slate-200/70 dark:text-sky-400 dark:hover:bg-slate-800"
                    >
                      <Bell className="h-3.5 w-3.5" />
                      <span>{t('chat.mute_off')}</span>
                    </button>
                  )}
                  {MUTE_OPTIONS.map((option) => (
                    <button
                      key={option.duration}
                      type="button"
                      onClick={() => {
                        muteMutation.mutate({
                          id: openMenu.conversation.id,
                          duration: option.duration,
                        })
                        setOpenMenu(null)
                      }}
                      className="w-full rounded-md px-2 py-1.5 text-left text-xs text-slate-700 hover:bg-slate-200/70 dark:text-slate-200 dark:hover:bg-slate-800"
                    >
                      {t(option.labelKey)}
                    </button>
                  ))}
                </div>
              )}
            </div>

            {/* 5. Ẩn trò chuyện */}
            <button
              type="button"
              onClick={() => {
                const targetId = openMenu.conversation.id
                const targetName = openMenu.displayName
                setOpenMenu(null)
                if (!hasPin) {
                  setPinSetupTarget({ id: targetId, name: targetName })
                  return
                }
                hideMutation.mutate({ id: targetId })
              }}
              className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
            >
              <EyeOff className="h-4 w-4 shrink-0 text-slate-500 dark:text-slate-400" />
              <span>{t('chat.actions.hide')}</span>
            </button>

            <div className="my-1 border-t border-slate-100 dark:border-slate-700/70" />

            {/* 6. Xóa hội thoại */}
            <button
              type="button"
              onClick={() => {
                setDeleteTarget({ id: openMenu.conversation.id, name: openMenu.displayName })
                setOpenMenu(null)
              }}
              className="flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-xs font-semibold text-rose-600 hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
            >
              <Trash2 className="h-4 w-4 shrink-0" />
              <span>{t('chat.actions.delete_for_me')}</span>
            </button>
          </div>,
          document.body,
        )}

      {categoryMenuPos &&
        createPortal(
          <div
            ref={categoryPopoverRef}
            style={{ top: categoryMenuPos.top, left: categoryMenuPos.left }}
            className="fixed z-50 w-58 rounded-2xl border border-slate-200 bg-white p-2 shadow-xl dark:border-slate-700 dark:bg-[#1B2232]"
            role="dialog"
            aria-label={t('chat.categories.filter_heading')}
          >
            <p className="px-2 py-1.5 text-xs font-bold text-slate-800 dark:text-slate-100">
              {t('chat.categories.filter_heading')}
            </p>
            <div className="space-y-0.5">
              {CONVERSATION_CATEGORIES.map((category) => {
                const checked = selectedCategories.includes(category.id)
                return (
                  <button
                    key={category.id}
                    type="button"
                    onClick={() => toggleFilterCategory(category.id)}
                    className="flex w-full items-center gap-2.5 rounded-xl px-2 py-2 text-left text-xs font-medium text-slate-700 hover:bg-slate-100 dark:text-slate-200 dark:hover:bg-slate-700/60"
                  >
                    <span
                      className={cn(
                        'flex h-4 w-4 shrink-0 items-center justify-center rounded border transition-colors',
                        checked
                          ? 'border-sky-600 bg-sky-600 text-white dark:border-sky-500 dark:bg-sky-500'
                          : 'border-slate-300 bg-transparent dark:border-slate-600',
                      )}
                    >
                      {checked && <Check className="h-3 w-3" strokeWidth={3} />}
                    </span>
                    <CategoryTagIcon className={cn('h-4 w-4', category.iconColorClass)} />
                    <span className="flex-1 truncate">{t(category.labelKey)}</span>
                  </button>
                )
              })}
            </div>
            <div className="mt-1.5 border-t border-slate-100 pt-1.5 dark:border-slate-700/70">
              <button
                type="button"
                disabled={selectedCategories.length === 0}
                onClick={() => setSelectedCategories([])}
                className="w-full rounded-lg px-2 py-1.5 text-center text-xs font-semibold text-sky-600 hover:bg-slate-100 disabled:pointer-events-none disabled:opacity-40 dark:text-sky-400 dark:hover:bg-slate-700/60"
              >
                {t('chat.categories.clear_all')}
              </button>
            </div>
          </div>,
          document.body,
        )}

      {creatingGroup && <CreateGroupDialog onClose={() => setCreatingGroup(false)} />}

      {searchingMessages && (
        <MessageSearchPanel
          conversationId={null}
          onClose={() => setSearchingMessages(false)}
          onPick={(result, query) => {
            setSearchingMessages(false)
            navigate(
              `/messages/${result.conversationId}?focus=${result.messageId}&q=${encodeURIComponent(query)}`,
            )
          }}
        />
      )}

      {pinSetupTarget && (
        <HiddenPinSetupModal
          key={pinSetupTarget.id}
          conversationId={pinSetupTarget.id}
          conversationName={pinSetupTarget.name}
          onClose={() => setPinSetupTarget(null)}
          onHiddenSuccess={() => {
            invalidateConversationQueries(pinSetupTarget.id)
            if (pinSetupTarget.id === activeConversationId) {
              navigate('/messages', { replace: true })
            }
          }}
        />
      )}

      {showHiddenModal && (
        <HiddenConversationsModal
          key={hasPin ? 'has-pin' : 'no-pin'}
          hasPin={hasPin}
          onClose={() => setShowHiddenModal(false)}
          onSelectConversation={(id) => navigate(`/messages/${id}`)}
          onUpdated={() => invalidateConversationQueries()}
        />
      )}

      {deleteTarget && (
        <DeleteConversationConfirmModal
          conversationName={deleteTarget.name}
          isDeleting={deleteForMeMutation.isPending}
          onCancel={() => setDeleteTarget(null)}
          onConfirm={() => deleteForMeMutation.mutate(deleteTarget.id)}
        />
      )}
    </section>
  )
}

function ConversationLastMessagePreview({
  conversation,
  isUnread,
}: {
  conversation: ConversationSummary
  isUnread: boolean
}) {
  const { t } = useTranslation()
  const last = conversation.lastMessage
  const isGroup = conversation.type === 'Group'
  const decrypted = useDecryptedMessage(
    conversation.id,
    last?.preview,
    Boolean(last?.isEncrypted),
  )

  let previewText: string
  if (!last) {
    previewText = isGroup
      ? t('chat.member_count', { count: conversation.memberCount })
      : t('chat.no_message_yet')
  } else if (last.isDeleted) {
    previewText = t('chat.recalled')
  } else if (last.type === 'Call') {
    previewText = formatCallMessage(last.preview, t)
  } else {
    const attachmentFallback =
      last.type === 'Video'
        ? t('chat.video_preview')
        : last.type === 'File'
          ? t('chat.file_preview')
          : last.type === 'Image'
            ? t('chat.image_preview')
            : ''

    if (decrypted.encrypted) {
      if (decrypted.decrypting || decrypted.failed) {
        previewText = t('e2ee.encrypted_preview')
      } else {
        previewText = decrypted.text || attachmentFallback || t('e2ee.encrypted_preview')
      }
    } else {
      previewText = last.preview || attachmentFallback
    }
  }

  return (
    <p
      className={cn(
        'truncate text-xs',
        isUnread
          ? 'font-semibold text-slate-800 dark:text-slate-200'
          : 'text-slate-500 dark:text-slate-400',
      )}
    >
      {previewText}
    </p>
  )
}
