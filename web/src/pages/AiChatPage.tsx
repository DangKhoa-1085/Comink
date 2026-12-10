import { useEffect, useLayoutEffect, useRef, useState, type ChangeEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Bot,
  Check,
  Copy,
  FileText,
  Loader2,
  Menu,
  MessageSquarePlus,
  Paperclip,
  Send,
  Sparkles,
  Trash2,
  X,
} from 'lucide-react'
import { aiApi } from '../api/ai'
import type { AiMessage } from '../api/types'
import { AI_ATTACHMENT_ACCEPT, validateAiAttachment } from '../lib/aiAttachment'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { timeAgo } from '../lib/format'
import { formatFileSize } from '../lib/mediaValidation'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Alert, Card, Spinner } from '../components/ui/Feedback'
import { AiMarkdownContent } from '../components/ai/AiMarkdownContent'

/** Trang Trợ lý Chatbox AI (Google Gemini): quản lý nhiều phiên hội thoại, đếm lượt dùng ngày và gợi ý nhanh. */
export function AiChatPage() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [activeId, setActiveId] = useState<string | null>(null)
  const [draft, setDraft] = useState('')
  const [selectedFile, setSelectedFile] = useState<File | null>(null)
  const [pendingPrompt, setPendingPrompt] = useState<{ text: string; fileName?: string } | null>(null)
  const [sidebarOpen, setSidebarOpen] = useState(false)
  const [copiedId, setCopiedId] = useState<string | null>(null)
  const bottomRef = useRef<HTMLDivElement | null>(null)
  const textareaRef = useRef<HTMLTextAreaElement | null>(null)
  const fileInputRef = useRef<HTMLInputElement | null>(null)

  const quotaQuery = useQuery({
    queryKey: ['ai', 'quota'],
    queryFn: aiApi.getQuota,
  })

  const conversationsQuery = useQuery({
    queryKey: ['ai', 'conversations'],
    queryFn: aiApi.listConversations,
  })

  const messagesQuery = useQuery({
    queryKey: ['ai', 'messages', activeId],
    queryFn: () => aiApi.getMessages(activeId!),
    enabled: Boolean(activeId),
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

  const messages = activeId ? (messagesQuery.data ?? []) : []

  useLayoutEffect(() => {
    const el = textareaRef.current
    if (!el) return
    el.style.height = 'auto'
    const maxHeight = 128
    const nextHeight = Math.max(44, Math.min(el.scrollHeight, maxHeight))
    el.style.height = `${nextHeight}px`
    el.style.overflowY = el.scrollHeight > maxHeight ? 'auto' : 'hidden'
  }, [draft])

  useEffect(() => {
    bottomRef.current?.scrollIntoView({ behavior: 'smooth' })
  }, [messages.length, pendingPrompt])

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

  return (
    <div className="mx-auto flex h-[calc(100vh-8.5rem)] min-h-[540px] max-w-6xl gap-4">
      {/* Sidebar danh sách phiên chat AI */}
      <aside
        className={`${
          sidebarOpen ? 'fixed inset-y-4 left-4 z-40 flex w-72 shadow-2xl' : 'hidden lg:flex lg:w-72'
        } shrink-0 flex-col overflow-hidden rounded-2xl border border-slate-200/90 bg-white dark:border-slate-800 dark:bg-[#121826]`}
      >
        <div className="flex items-center justify-between gap-2 border-b border-slate-200/80 p-3 dark:border-slate-800">
          <Button
            size="sm"
            className="flex-1 justify-start"
            onClick={() => {
              setActiveId(null)
              setSidebarOpen(false)
            }}
          >
            <MessageSquarePlus className="h-4 w-4" />
            {t('ai.new_chat')}
          </Button>
          <button
            type="button"
            onClick={() => setSidebarOpen(false)}
            className="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 lg:hidden dark:hover:bg-slate-800"
            aria-label={t('common.close')}
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <div className="flex-1 overflow-y-auto p-2 space-y-1">
          {conversationsQuery.isLoading ? (
            <div className="flex items-center gap-2 p-3 text-xs text-slate-500">
              <Spinner /> {t('common.loading')}
            </div>
          ) : conversations.length === 0 ? (
            <p className="px-3 py-6 text-center text-xs text-slate-400">{t('ai.history_empty')}</p>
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
                      setSidebarOpen(false)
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
                    className="rounded-lg p-1 text-slate-400 opacity-0 transition hover:bg-rose-50 hover:text-rose-600 group-hover:opacity-100 focus:opacity-100 dark:hover:bg-rose-500/10"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </button>
                </div>
              )
            })
          )}
        </div>

        {/* Hạn mức lượt dùng trong ngày */}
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
            <p className="mt-1.5 truncate text-[11px] text-slate-400">
              {quota.provider} · {quota.model}
            </p>
          </div>
        )}
      </aside>

      {/* Khung chat chính */}
      <Card className="flex min-w-0 flex-1 flex-col overflow-hidden p-0">
        <header className="flex items-center justify-between gap-3 border-b border-slate-200/80 px-4 py-3 dark:border-slate-800">
          <div className="flex min-w-0 items-center gap-2.5">
            <button
              type="button"
              onClick={() => setSidebarOpen(true)}
              className="rounded-lg p-1.5 text-slate-600 hover:bg-slate-100 lg:hidden dark:text-slate-300 dark:hover:bg-slate-800"
              aria-label={t('ai.open_history')}
            >
              <Menu className="h-4 w-4" />
            </button>
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-sky-500 to-cyan-500 text-white shadow-xs">
              <Sparkles className="h-4 w-4" />
            </span>
            <div className="min-w-0">
              <h1 className="truncate text-sm font-bold text-slate-900 dark:text-slate-100">
                {t('ai.title')}
              </h1>
              <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                {t('ai.subtitle')}
              </p>
            </div>
          </div>

          {quota && (
            <span className="hidden shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full bg-sky-50 px-3 py-1 text-xs font-semibold text-sky-700 sm:inline-flex dark:bg-sky-500/15 dark:text-sky-300">
              {t('ai.remaining_badge', { count: quota.remainingToday })}
            </span>
          )}
        </header>

        {quota && !quota.isAvailable && (
          <div className="p-4 pb-0">
            <Alert variant="info">{t('ai.not_configured_notice')}</Alert>
          </div>
        )}

        {/* Khu vực tin nhắn */}
        <div className="flex-1 overflow-y-auto p-4 sm:p-5 space-y-4">
          {activeId && messagesQuery.isLoading ? (
            <div className="flex items-center justify-center gap-2 py-12 text-xs text-slate-500">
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
            <div className="mx-auto flex h-full max-w-xl flex-col items-center justify-center gap-5 py-6 text-center">
              <span className="flex h-14 w-14 items-center justify-center rounded-2xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                <Bot className="h-7 w-7" />
              </span>
              <div className="space-y-1.5">
                <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
                  {t('ai.welcome_title')}
                </h2>
                <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">
                  {t('ai.welcome_desc')}
                </p>
              </div>

              <div className="grid w-full grid-cols-1 gap-2 sm:grid-cols-2">
                {promptSuggestions.map((prompt) => (
                  <button
                    key={prompt}
                    type="button"
                    disabled={sendMutation.isPending}
                    onClick={() => submitMessage(prompt)}
                    className="rounded-xl border border-slate-200 bg-slate-50/70 p-3 text-left text-xs font-medium text-slate-700 transition-colors hover:border-sky-300 hover:bg-sky-50/60 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-200 dark:hover:border-sky-500/50 dark:hover:bg-sky-500/10"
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
                    className={`flex gap-3 ${isUser ? 'justify-end' : 'justify-start'}`}
                  >
                    {!isUser && (
                      <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                        <Bot className="h-4 w-4" />
                      </span>
                    )}
                    <div
                      className={`group relative max-w-[85%] rounded-2xl px-4 py-3 text-sm leading-relaxed ${
                        isUser
                          ? 'rounded-br-sm bg-sky-500 text-white'
                          : 'rounded-bl-sm border border-slate-200 bg-slate-50 text-slate-800 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-100'
                      }`}
                    >
                      {isUser ? (
                        <p className="whitespace-pre-wrap break-words">{msg.content}</p>
                      ) : (
                        <>
                          <AiMarkdownContent content={msg.content} />
                          <div className="mt-2 flex items-center justify-end">
                            <button
                              type="button"
                              onClick={() => void handleCopy(msg.id, msg.content)}
                              className="inline-flex items-center gap-1 rounded-md px-2 py-0.5 text-[11px] text-slate-400 transition hover:bg-slate-200/70 hover:text-slate-700 dark:hover:bg-slate-800 dark:hover:text-slate-200"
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
                  <div className="max-w-[85%] rounded-2xl rounded-br-sm bg-sky-500/90 px-4 py-3 text-sm text-white">
                    {pendingPrompt.fileName && (
                      <p className="mb-1 flex items-center gap-1.5 text-xs font-semibold text-white/95">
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
                <div className="flex items-center gap-3">
                  <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                    <Bot className="h-4 w-4" />
                  </span>
                  <div className="inline-flex items-center gap-2 rounded-2xl border border-slate-200 bg-slate-50 px-4 py-2.5 text-xs text-slate-500 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-300">
                    <Loader2 className="h-3.5 w-3.5 animate-spin text-sky-500" />
                    {pendingPrompt?.fileName ? t('ai.attachment_sending') : t('ai.thinking')}
                  </div>
                </div>
              )}
              <div ref={bottomRef} />
            </>
          )}
        </div>

        {/* Ô nhập tin nhắn + đính kèm tệp */}
        <div className="border-t border-slate-200/80 bg-white p-3 dark:border-slate-800 dark:bg-[#121826]">
          {selectedFile && (
            <div className="mb-2 flex items-center justify-between gap-2 rounded-xl border border-sky-200 bg-sky-50/70 px-3 py-1.5 text-xs text-sky-800 dark:border-sky-900/60 dark:bg-sky-500/10 dark:text-sky-200">
              <div className="flex min-w-0 items-center gap-2">
                <FileText className="h-4 w-4 shrink-0 text-sky-600 dark:text-sky-400" />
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
            className="flex items-end gap-2"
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
              className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl border border-slate-200 bg-slate-50 text-slate-600 transition-colors hover:border-sky-300 hover:text-sky-600 disabled:opacity-50 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-300 dark:hover:border-sky-500/50 dark:hover:text-sky-400"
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
              placeholder={t('ai.input_placeholder')}
              className="min-h-[44px] max-h-32 flex-1 resize-none overflow-y-hidden rounded-xl border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-sm leading-6 outline-none focus:border-sky-400 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100 dark:focus:bg-[#0B0F1A]"
            />
            <Button
              type="submit"
              disabled={sendMutation.isPending || (draft.trim().length === 0 && !selectedFile)}
              className="h-11 shrink-0 px-4"
            >
              {sendMutation.isPending ? (
                <Loader2 className="h-4 w-4 animate-spin" />
              ) : (
                <Send className="h-4 w-4" />
              )}
              <span className="hidden sm:inline">{t('ai.send_btn')}</span>
            </Button>
          </form>
        </div>
      </Card>
    </div>
  )
}
