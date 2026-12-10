import { useEffect, useLayoutEffect, useRef, useState, type ChangeEvent, type PointerEvent } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Bot,
  Check,
  Copy,
  FileText,
  History,
  Loader2,
  Maximize2,
  MessageSquarePlus,
  Paperclip,
  Send,
  Sparkles,
  Trash2,
  X,
} from 'lucide-react'
import { aiApi } from '../../api/ai'
import type { AiMessage } from '../../api/types'
import { AI_ATTACHMENT_ACCEPT, validateAiAttachment } from '../../lib/aiAttachment'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { timeAgo } from '../../lib/format'
import { formatFileSize } from '../../lib/mediaValidation'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Alert, Spinner } from '../ui/Feedback'
import { AiMarkdownContent } from './AiMarkdownContent'

const BUBBLE_POS_STORAGE_KEY = 'comink.aiBubblePos'
const BUBBLE_SIZE = 52
const VIEWPORT_MARGIN = 12

interface Point {
  left: number
  top: number
}

interface ViewportSize {
  width: number
  height: number
}

function getViewportSize(): ViewportSize {
  if (typeof window === 'undefined') {
    return { width: 1200, height: 800 }
  }
  return { width: window.innerWidth, height: window.innerHeight }
}

function getDefaultBubblePos(isConversationDetail: boolean, viewport: ViewportSize): Point {
  const bottomOffset = isConversationDetail ? 80 : 20
  return {
    left: Math.max(VIEWPORT_MARGIN, viewport.width - BUBBLE_SIZE - 20),
    top: Math.max(VIEWPORT_MARGIN, viewport.height - BUBBLE_SIZE - bottomOffset),
  }
}

function clampBubblePos(pos: Point, viewport: ViewportSize): Point {
  const maxLeft = Math.max(VIEWPORT_MARGIN, viewport.width - BUBBLE_SIZE - VIEWPORT_MARGIN)
  const maxTop = Math.max(VIEWPORT_MARGIN, viewport.height - BUBBLE_SIZE - VIEWPORT_MARGIN)
  return {
    left: Math.min(Math.max(VIEWPORT_MARGIN, pos.left), maxLeft),
    top: Math.min(Math.max(VIEWPORT_MARGIN, pos.top), maxTop),
  }
}

function getPanelDimensions(viewport: ViewportSize): { width: number; height: number } {
  return {
    width: Math.min(390, viewport.width - 16),
    height: Math.min(560, viewport.height - 64),
  }
}

function clampPanelPos(pos: Point, viewport: ViewportSize): Point {
  const { width, height } = getPanelDimensions(viewport)
  const maxLeft = Math.max(8, viewport.width - width - 8)
  const maxTop = Math.max(8, viewport.height - height - 8)
  return {
    left: Math.min(Math.max(8, pos.left), maxLeft),
    top: Math.min(Math.max(8, pos.top), maxTop),
  }
}

function loadSavedBubblePos(): Point | null {
  try {
    const raw = localStorage.getItem(BUBBLE_POS_STORAGE_KEY)
    if (!raw) return null
    const parsed = JSON.parse(raw) as Partial<Point>
    if (typeof parsed.left === 'number' && typeof parsed.top === 'number') {
      return clampBubblePos({ left: parsed.left, top: parsed.top }, getViewportSize())
    }
  } catch {
    // Bỏ qua nếu localStorage không khả dụng.
  }
  return null
}

/**
 * Bóng chat Trợ lý AI nổi kéo thả được ở mọi trang sau khi đăng nhập:
 * - Hỗ trợ kéo thả tự do cả khi thu gọn (nút tròn) lẫn khi mở popup (kéo ở header).
 * - Hiển thị Markdown + KaTeX và cho phép đính kèm tệp dữ liệu cho AI đọc.
 */
export function AiChatWidget() {
  const { t, i18n } = useTranslation()
  const location = useLocation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const isAiFullPage = location.pathname === '/ai'
  const isConversationDetailRoute = /^\/messages\/[^/]+/.test(location.pathname)

  const [viewport, setViewport] = useState<ViewportSize>(getViewportSize)
  const [customBubblePos, setCustomBubblePos] = useState<Point | null>(loadSavedBubblePos)
  const [panelPos, setPanelPos] = useState<Point>(() => {
    const vp = getViewportSize()
    return clampPanelPos({ left: vp.width - 410, top: vp.height - 580 }, vp)
  })

  const bubblePos = customBubblePos
    ? clampBubblePos(customBubblePos, viewport)
    : getDefaultBubblePos(isConversationDetailRoute, viewport)
  const clampedPanelPos = clampPanelPos(panelPos, viewport)

  const [open, setOpen] = useState(false)
  const [historyOpen, setHistoryOpen] = useState(false)
  const [activeId, setActiveId] = useState<string | null>(null)
  const [draft, setDraft] = useState('')
  const [selectedFile, setSelectedFile] = useState<File | null>(null)
  const [pendingPrompt, setPendingPrompt] = useState<{ text: string; fileName?: string } | null>(null)
  const [copiedId, setCopiedId] = useState<string | null>(null)

  const bottomRef = useRef<HTMLDivElement | null>(null)
  const textareaRef = useRef<HTMLTextAreaElement | null>(null)
  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const bubbleDragRef = useRef<{
    pointerId: number
    startX: number
    startY: number
    originLeft: number
    originTop: number
    moved: boolean
  } | null>(null)
  const panelDragRef = useRef<{
    pointerId: number
    startX: number
    startY: number
    originLeft: number
    originTop: number
  } | null>(null)

  const quotaQuery = useQuery({
    queryKey: ['ai', 'quota'],
    queryFn: aiApi.getQuota,
    enabled: open && !isAiFullPage,
  })

  const conversationsQuery = useQuery({
    queryKey: ['ai', 'conversations'],
    queryFn: aiApi.listConversations,
    enabled: open && !isAiFullPage,
  })

  const messagesQuery = useQuery({
    queryKey: ['ai', 'messages', activeId],
    queryFn: () => aiApi.getMessages(activeId!),
    enabled: open && !isAiFullPage && Boolean(activeId),
  })

  const sendMutation = useMutation({
    mutationFn: (payload: { messageText: string; file: File | null }) =>
      aiApi.sendChat({
        conversationId: activeId,
        message: payload.messageText,
        language: i18n.language,
        file: payload.file,
      }),
    onMutate: (payload) => {
      setPendingPrompt({
        text: payload.messageText,
        fileName: payload.file?.name,
      })
      setDraft('')
      setSelectedFile(null)
      if (fileInputRef.current) {
        fileInputRef.current.value = ''
      }
      setHistoryOpen(false)
    },
    onSuccess: (res) => {
      setPendingPrompt(null)
      setActiveId(res.conversation.id)
      queryClient.setQueryData(['ai', 'quota'], res.quota)
      void queryClient.invalidateQueries({ queryKey: ['ai', 'conversations'] })
      queryClient.setQueryData<AiMessage[]>(['ai', 'messages', res.conversation.id], (old) => {
        const existing = old ?? []
        return [...existing, res.userMessage, res.assistantMessage]
      })
    },
    onError: (err, payload) => {
      setPendingPrompt(null)
      setDraft(payload.messageText)
      setSelectedFile(payload.file)
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
      void queryClient.invalidateQueries({ queryKey: ['ai', 'quota'] })
    },
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => aiApi.deleteConversation(id),
    onSuccess: (_res, deletedId) => {
      toast.success(t('ai.deleted_conversation'))
      if (activeId === deletedId) {
        setActiveId(null)
      }
      void queryClient.invalidateQueries({ queryKey: ['ai', 'conversations'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  // Luôn cập nhật kích thước khung nhìn để kẹp bóng chat & popup gọn trên màn hình.
  useEffect(() => {
    const onResize = () => {
      setViewport(getViewportSize())
    }
    window.addEventListener('resize', onResize)
    return () => window.removeEventListener('resize', onResize)
  }, [])

  // Tự giãn chiều cao ô nhập theo nội dung; chỉ bật cuộn dọc khi vượt chiều cao tối đa để tránh hiện nút ▲▼ thừa.
  useLayoutEffect(() => {
    const el = textareaRef.current
    if (!el || !open) return
    el.style.height = 'auto'
    const maxHeight = 96
    const nextHeight = Math.max(38, Math.min(el.scrollHeight, maxHeight))
    el.style.height = `${nextHeight}px`
    el.style.overflowY = el.scrollHeight > maxHeight ? 'auto' : 'hidden'
  }, [draft, open])

  const messages = activeId ? (messagesQuery.data ?? []) : []

  useEffect(() => {
    if (open) {
      bottomRef.current?.scrollIntoView({ behavior: 'smooth' })
    }
  }, [open, messages.length, pendingPrompt])

  if (isAiFullPage) {
    return null
  }

  const openWidgetNearBubble = () => {
    const { width, height } = getPanelDimensions(viewport)
    const centeredLeft = bubblePos.left + BUBBLE_SIZE - width
    const aboveTop = bubblePos.top + BUBBLE_SIZE - height
    setPanelPos(clampPanelPos({ left: centeredLeft, top: aboveTop }, viewport))
    setOpen(true)
  }

  const handleBubblePointerDown = (e: PointerEvent<HTMLButtonElement>) => {
    if (e.button !== 0) return
    e.currentTarget.setPointerCapture(e.pointerId)
    bubbleDragRef.current = {
      pointerId: e.pointerId,
      startX: e.clientX,
      startY: e.clientY,
      originLeft: bubblePos.left,
      originTop: bubblePos.top,
      moved: false,
    }
  }

  const handleBubblePointerMove = (e: PointerEvent<HTMLButtonElement>) => {
    const drag = bubbleDragRef.current
    if (!drag || drag.pointerId !== e.pointerId) return
    const dx = e.clientX - drag.startX
    const dy = e.clientY - drag.startY
    if (!drag.moved && Math.hypot(dx, dy) > 5) {
      drag.moved = true
    }
    if (drag.moved) {
      setCustomBubblePos(
        clampBubblePos({ left: drag.originLeft + dx, top: drag.originTop + dy }, viewport),
      )
    }
  }

  const handleBubblePointerUp = (e: PointerEvent<HTMLButtonElement>) => {
    const drag = bubbleDragRef.current
    if (!drag || drag.pointerId !== e.pointerId) return
    bubbleDragRef.current = null
    if (e.currentTarget.hasPointerCapture(e.pointerId)) {
      e.currentTarget.releasePointerCapture(e.pointerId)
    }

    if (drag.moved) {
      const dx = e.clientX - drag.startX
      const dy = e.clientY - drag.startY
      const next = clampBubblePos(
        { left: drag.originLeft + dx, top: drag.originTop + dy },
        viewport,
      )
      setCustomBubblePos(next)
      try {
        localStorage.setItem(BUBBLE_POS_STORAGE_KEY, JSON.stringify(next))
      } catch {
        // Bỏ qua nếu không ghi được localStorage.
      }
      return
    }

    openWidgetNearBubble()
  }

  const handleHeaderPointerDown = (e: PointerEvent<HTMLElement>) => {
    if (e.button !== 0) return
    if ((e.target as HTMLElement).closest('button')) return
    e.currentTarget.setPointerCapture(e.pointerId)
    panelDragRef.current = {
      pointerId: e.pointerId,
      startX: e.clientX,
      startY: e.clientY,
      originLeft: clampedPanelPos.left,
      originTop: clampedPanelPos.top,
    }
  }

  const handleHeaderPointerMove = (e: PointerEvent<HTMLElement>) => {
    const drag = panelDragRef.current
    if (!drag || drag.pointerId !== e.pointerId) return
    const dx = e.clientX - drag.startX
    const dy = e.clientY - drag.startY
    setPanelPos(clampPanelPos({ left: drag.originLeft + dx, top: drag.originTop + dy }, viewport))
  }

  const handleHeaderPointerUp = (e: PointerEvent<HTMLElement>) => {
    const drag = panelDragRef.current
    if (!drag || drag.pointerId !== e.pointerId) return
    panelDragRef.current = null
    if (e.currentTarget.hasPointerCapture(e.pointerId)) {
      e.currentTarget.releasePointerCapture(e.pointerId)
    }
  }

  const handlePickFile = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    if (!file) return
    const validationError = validateAiAttachment(file)
    if (validationError === 'too_large') {
      toast.error(t('ai.file_too_large'))
      e.target.value = ''
      return
    }
    if (validationError === 'unsupported') {
      toast.error(t('ai.file_unsupported'))
      e.target.value = ''
      return
    }
    setSelectedFile(file)
  }

  const submitMessage = (text?: string) => {
    const content = (text ?? draft).trim()
    const fileToSend = text ? null : selectedFile
    if ((!content && !fileToSend) || sendMutation.isPending) {
      return
    }
    sendMutation.mutate({ messageText: content, file: fileToSend })
  }

  const handleCopy = async (id: string, content: string) => {
    try {
      await navigator.clipboard.writeText(content)
      setCopiedId(id)
      window.setTimeout(() => setCopiedId((prev) => (prev === id ? null : prev)), 1500)
    } catch {
      toast.error(t('common.error_title'))
    }
  }

  const quota = quotaQuery.data
  const conversations = conversationsQuery.data ?? []
  const promptSuggestions = [
    t('ai.prompt_1'),
    t('ai.prompt_2'),
    t('ai.prompt_3'),
    t('ai.prompt_4'),
  ]

  if (!open) {
    return (
      <button
        type="button"
        onPointerDown={handleBubblePointerDown}
        onPointerMove={handleBubblePointerMove}
        onPointerUp={handleBubblePointerUp}
        onPointerCancel={handleBubblePointerUp}
        style={{ left: bubblePos.left, top: bubblePos.top }}
        aria-label={t('ai.bubble_open')}
        title={t('ai.bubble_open')}
        className="fixed z-40 flex h-[52px] w-[52px] cursor-grab touch-none select-none items-center justify-center rounded-full bg-gradient-to-br from-sky-500 to-cyan-500 text-white shadow-lg shadow-sky-500/30 ring-2 ring-white/80 transition-transform hover:scale-105 hover:shadow-xl active:cursor-grabbing active:scale-95 dark:ring-slate-900"
      >
        <Sparkles className="h-5 w-5" />
      </button>
    )
  }

  return (
    <section
      aria-label={t('ai.title')}
      style={{ left: clampedPanelPos.left, top: clampedPanelPos.top }}
      className="fixed z-40 flex h-[min(560px,calc(100dvh-4rem))] w-[min(390px,calc(100vw-1rem))] flex-col overflow-hidden rounded-2xl border border-slate-200/90 bg-white shadow-2xl dark:border-slate-800 dark:bg-[#121826]"
    >
      {/* Header kéo thả được của bóng chat */}
      <header
        onPointerDown={handleHeaderPointerDown}
        onPointerMove={handleHeaderPointerMove}
        onPointerUp={handleHeaderPointerUp}
        onPointerCancel={handleHeaderPointerUp}
        className="flex shrink-0 cursor-grab touch-none select-none items-center justify-between gap-2 border-b border-slate-200/80 px-3.5 py-2.5 active:cursor-grabbing dark:border-slate-800"
      >
        <div className="flex min-w-0 items-center gap-2">
          <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-sky-500 to-cyan-500 text-white shadow-xs">
            <Sparkles className="h-4 w-4" />
          </span>
          <div className="min-w-0">
            <h2 className="truncate text-xs font-bold text-slate-900 dark:text-slate-100">
              {t('ai.title')}
            </h2>
            {quota && (
              <p className="truncate text-[11px] font-medium text-sky-600 dark:text-sky-400">
                {t('ai.remaining_badge', { count: quota.remainingToday })}
              </p>
            )}
          </div>
        </div>

        <div className="flex shrink-0 items-center gap-0.5">
          <button
            type="button"
            onClick={() => setHistoryOpen((prev) => !prev)}
            title={t('ai.open_history')}
            aria-label={t('ai.open_history')}
            className={`rounded-lg p-1.5 transition-colors ${
              historyOpen
                ? 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300'
                : 'text-slate-500 hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800'
            }`}
          >
            <History className="h-4 w-4" />
          </button>
          <button
            type="button"
            onClick={() => {
              setActiveId(null)
              setHistoryOpen(false)
            }}
            title={t('ai.new_chat')}
            aria-label={t('ai.new_chat')}
            className="rounded-lg p-1.5 text-slate-500 transition-colors hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800"
          >
            <MessageSquarePlus className="h-4 w-4" />
          </button>
          <button
            type="button"
            onClick={() => {
              setOpen(false)
              navigate('/ai')
            }}
            title={t('ai.expand_fullscreen')}
            aria-label={t('ai.expand_fullscreen')}
            className="rounded-lg p-1.5 text-slate-500 transition-colors hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800"
          >
            <Maximize2 className="h-4 w-4" />
          </button>
          <button
            type="button"
            onClick={() => setOpen(false)}
            title={t('ai.bubble_close')}
            aria-label={t('ai.bubble_close')}
            className="rounded-lg p-1.5 text-slate-500 transition-colors hover:bg-slate-100 dark:text-slate-400 dark:hover:bg-slate-800"
          >
            <X className="h-4 w-4" />
          </button>
        </div>
      </header>

      {/* Thân popup (chứa ngăn kéo lịch sử hoặc danh sách tin nhắn) */}
      <div className="relative flex min-h-0 flex-1 flex-col">
        {historyOpen && (
          <div className="absolute inset-0 z-10 flex flex-col bg-white dark:bg-[#121826]">
            <div className="flex items-center justify-between border-b border-slate-200/80 px-3.5 py-2.5 dark:border-slate-800">
              <span className="text-xs font-bold text-slate-800 dark:text-slate-100">
                {t('ai.history_title')}
              </span>
              <button
                type="button"
                onClick={() => setHistoryOpen(false)}
                className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800"
                aria-label={t('common.close')}
              >
                <X className="h-3.5 w-3.5" />
              </button>
            </div>

            <div className="flex-1 space-y-1 overflow-y-auto p-2">
              {conversationsQuery.isLoading ? (
                <div className="flex items-center gap-2 p-3 text-xs text-slate-500">
                  <Spinner /> {t('common.loading')}
                </div>
              ) : conversations.length === 0 ? (
                <p className="px-3 py-8 text-center text-xs text-slate-400">
                  {t('ai.history_empty')}
                </p>
              ) : (
                conversations.map((conv) => {
                  const isSelected = conv.id === activeId
                  return (
                    <div
                      key={conv.id}
                      className={`group flex items-center gap-1 rounded-xl px-2.5 py-2 transition-colors ${
                        isSelected
                          ? 'bg-sky-50 text-sky-700 dark:bg-sky-500/15 dark:text-sky-300'
                          : 'text-slate-700 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800/70'
                      }`}
                    >
                      <button
                        type="button"
                        onClick={() => {
                          setActiveId(conv.id)
                          setHistoryOpen(false)
                        }}
                        className="min-w-0 flex-1 text-left"
                      >
                        <p className="truncate text-xs font-semibold">{conv.title}</p>
                        <p className="text-[11px] text-slate-400">
                          {timeAgo(conv.updatedAt, i18n.language)}
                        </p>
                      </button>
                      <button
                        type="button"
                        onClick={() => deleteMutation.mutate(conv.id)}
                        disabled={deleteMutation.isPending}
                        aria-label={t('ai.delete_chat')}
                        title={t('ai.delete_chat')}
                        className="rounded-lg p-1 text-slate-400 transition hover:bg-rose-50 hover:text-rose-600 dark:hover:bg-rose-500/10"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  )
                })
              )}
            </div>

            {quota && (
              <div className="border-t border-slate-200/80 bg-slate-50/70 p-3 text-xs dark:border-slate-800 dark:bg-[#0D1320]">
                <div className="flex items-center justify-between font-semibold text-slate-700 dark:text-slate-200">
                  <span>{t('ai.daily_quota_label')}</span>
                  <span className="tabular-nums text-sky-600 dark:text-sky-400">
                    {quota.usedToday}/{quota.dailyLimit}
                  </span>
                </div>
                <div className="mt-1.5 h-1.5 w-full overflow-hidden rounded-full bg-slate-200 dark:bg-slate-800">
                  <div
                    className="h-full rounded-full bg-sky-500 transition-all"
                    style={{
                      width: `${quota.dailyLimit > 0 ? Math.min(100, (quota.usedToday / quota.dailyLimit) * 100) : 100}%`,
                    }}
                  />
                </div>
                <p className="mt-1 truncate text-[11px] text-slate-400">
                  {quota.provider} · {quota.model}
                </p>
              </div>
            )}
          </div>
        )}

        {quota && !quota.isAvailable && (
          <div className="p-3 pb-0">
            <Alert variant="info">{t('ai.not_configured_notice')}</Alert>
          </div>
        )}

        <div className="flex-1 space-y-3 overflow-y-auto p-3.5">
          {activeId && messagesQuery.isLoading ? (
            <div className="flex items-center justify-center gap-2 py-10 text-xs text-slate-500">
              <Spinner /> {t('common.loading')}
            </div>
          ) : activeId && messagesQuery.isError ? (
            <Alert variant="error">
              <p className="mb-2">{t('common.error_title')}</p>
              <Button size="sm" variant="outline" onClick={() => void messagesQuery.refetch()}>
                {t('common.retry')}
              </Button>
            </Alert>
          ) : messages.length === 0 && !pendingPrompt ? (
            <div className="flex h-full flex-col items-center justify-center gap-3.5 py-4 text-center">
              <span className="flex h-11 w-11 items-center justify-center rounded-2xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                <Bot className="h-5 w-5" />
              </span>
              <div className="space-y-1 px-2">
                <h3 className="text-sm font-bold text-slate-900 dark:text-slate-100">
                  {t('ai.welcome_title')}
                </h3>
                <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">
                  {t('ai.welcome_desc')}
                </p>
              </div>

              <div className="w-full space-y-1.5">
                {promptSuggestions.map((prompt) => (
                  <button
                    key={prompt}
                    type="button"
                    disabled={sendMutation.isPending}
                    onClick={() => submitMessage(prompt)}
                    className="w-full rounded-xl border border-slate-200 bg-slate-50/70 px-3 py-2 text-left text-xs font-medium text-slate-700 transition-colors hover:border-sky-300 hover:bg-sky-50/60 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-200 dark:hover:border-sky-500/50 dark:hover:bg-sky-500/10"
                  >
                    {prompt}
                  </button>
                ))}
              </div>
            </div>
          ) : (
            <>
              {messages.map((msg) => {
                const isUser = msg.role === 'User'
                return (
                  <div
                    key={msg.id}
                    className={`flex gap-2 ${isUser ? 'justify-end' : 'justify-start'}`}
                  >
                    {!isUser && (
                      <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                        <Bot className="h-3.5 w-3.5" />
                      </span>
                    )}
                    <div
                      className={`max-w-[85%] rounded-2xl px-3.5 py-2.5 ${
                        isUser
                          ? 'rounded-br-sm bg-sky-500 text-sm text-white'
                          : 'rounded-bl-sm border border-slate-200 bg-slate-50 text-slate-800 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-100'
                      }`}
                    >
                      {isUser ? (
                        <p className="whitespace-pre-wrap break-words leading-relaxed">
                          {msg.content}
                        </p>
                      ) : (
                        <>
                          <AiMarkdownContent content={msg.content} />
                          <div className="mt-1.5 flex items-center justify-end">
                            <button
                              type="button"
                              onClick={() => void handleCopy(msg.id, msg.content)}
                              className="inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[11px] text-slate-400 transition hover:bg-slate-200/70 hover:text-slate-700 dark:hover:bg-slate-800 dark:hover:text-slate-200"
                            >
                              {copiedId === msg.id ? (
                                <>
                                  <Check className="h-3 w-3 text-emerald-500" />
                                  {t('ai.copied')}
                                </>
                              ) : (
                                <>
                                  <Copy className="h-3 w-3" />
                                  {t('ai.copy')}
                                </>
                              )}
                            </button>
                          </div>
                        </>
                      )}
                    </div>
                  </div>
                )
              })}

              {pendingPrompt && (
                <div className="flex justify-end">
                  <div className="max-w-[85%] rounded-2xl rounded-br-sm bg-sky-500/90 px-3.5 py-2.5 text-sm text-white">
                    {pendingPrompt.fileName && (
                      <p className="mb-1 flex items-center gap-1 text-xs font-semibold text-white/95">
                        <FileText className="h-3.5 w-3.5 shrink-0" />
                        <span className="truncate">{pendingPrompt.fileName}</span>
                      </p>
                    )}
                    {pendingPrompt.text && (
                      <p className="whitespace-pre-wrap break-words leading-relaxed">
                        {pendingPrompt.text}
                      </p>
                    )}
                  </div>
                </div>
              )}

              {sendMutation.isPending && (
                <div className="flex items-center gap-2">
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                    <Bot className="h-3.5 w-3.5" />
                  </span>
                  <div className="inline-flex items-center gap-2 rounded-2xl border border-slate-200 bg-slate-50 px-3 py-2 text-xs text-slate-500 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-300">
                    <Loader2 className="h-3.5 w-3.5 animate-spin text-sky-500" />
                    {pendingPrompt?.fileName ? t('ai.attachment_sending') : t('ai.thinking')}
                  </div>
                </div>
              )}
              <div ref={bottomRef} />
            </>
          )}
        </div>

        {/* Ô nhập gọn + đính kèm tệp */}
        <div className="shrink-0 border-t border-slate-200/80 bg-white p-2.5 dark:border-slate-800 dark:bg-[#121826]">
          {selectedFile && (
            <div className="mb-2 flex items-center justify-between gap-2 rounded-xl border border-sky-200 bg-sky-50/70 px-2.5 py-1.5 text-xs text-sky-800 dark:border-sky-900/60 dark:bg-sky-500/10 dark:text-sky-200">
              <div className="flex min-w-0 items-center gap-1.5">
                <FileText className="h-3.5 w-3.5 shrink-0 text-sky-600 dark:text-sky-400" />
                <span className="truncate font-medium">{selectedFile.name}</span>
                <span className="shrink-0 text-[11px] opacity-75">
                  ({formatFileSize(selectedFile.size)})
                </span>
              </div>
              <button
                type="button"
                onClick={() => {
                  setSelectedFile(null)
                  if (fileInputRef.current) {
                    fileInputRef.current.value = ''
                  }
                }}
                aria-label={t('ai.remove_file')}
                title={t('ai.remove_file')}
                className="shrink-0 rounded p-0.5 hover:bg-sky-200/60 dark:hover:bg-sky-900/60"
              >
                <X className="h-3.5 w-3.5" />
              </button>
            </div>
          )}

          <form
            className="flex items-end gap-1.5"
            onSubmit={(e) => {
              e.preventDefault()
              submitMessage()
            }}
          >
            <input
              ref={fileInputRef}
              type="file"
              accept={AI_ATTACHMENT_ACCEPT}
              onChange={handlePickFile}
              className="hidden"
            />
            <button
              type="button"
              onClick={() => fileInputRef.current?.click()}
              disabled={sendMutation.isPending}
              title={t('ai.file_supported_hint')}
              aria-label={t('ai.attach_file')}
              className="flex h-[38px] w-[38px] shrink-0 items-center justify-center rounded-xl border border-slate-200 bg-slate-50 text-slate-600 transition-colors hover:border-sky-300 hover:text-sky-600 disabled:opacity-50 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-300 dark:hover:border-sky-500/50 dark:hover:text-sky-400"
            >
              <Paperclip className="h-4 w-4" />
            </button>

            <textarea
              ref={textareaRef}
              value={draft}
              onChange={(e) => setDraft(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && !e.shiftKey) {
                  e.preventDefault()
                  submitMessage()
                }
              }}
              rows={1}
              maxLength={2000}
              placeholder={t('ai.input_placeholder_compact')}
              className="min-h-[38px] max-h-24 flex-1 resize-none overflow-y-hidden rounded-xl border border-slate-200 bg-slate-50 px-3 py-2 text-xs leading-5 outline-none focus:border-sky-400 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100 dark:focus:bg-[#0B0F1A]"
            />

            <Button
              type="submit"
              size="sm"
              disabled={sendMutation.isPending || (draft.trim().length === 0 && !selectedFile)}
              aria-label={t('ai.send_btn')}
              className="h-[38px] w-[38px] shrink-0 p-0"
            >
              {sendMutation.isPending ? (
                <Loader2 className="h-4 w-4 animate-spin" />
              ) : (
                <Send className="h-4 w-4" />
              )}
            </Button>
          </form>
        </div>
      </div>
    </section>
  )
}
