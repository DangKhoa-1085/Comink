import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  ArrowLeft,
  Ban,
  Bell,
  BellOff,
  ChevronDown,
  FileText,
  Film,
  ImagePlus,
  Images,
  Loader2,
  MoreHorizontal,
  Pencil,
  Phone,
  Pin,
  Play,
  Reply,
  Search,
  Send,
  ShieldCheck,
  Sparkles,
  Users,
  Video,
  X,
} from 'lucide-react'
import { aiApi } from '../api/ai'
import { callsApi, type CallType } from '../api/calls'
import { blocksApi } from '../api/blocks'
import type { SummarizeConversationResponse } from '../api/types'
import {
  conversationsApi,
  type ChatMessage,
  type Conversation,
  type MessageContext,
  type MessageSearchResult,
  type MuteDuration,
} from '../api/conversations'
import { mediaApi } from '../api/media'
import type { MediaResourceType } from '../api/types'
import { Avatar } from '../components/social/Avatar'
import { BlockUserConfirmModal } from '../components/social/BlockUserConfirmModal'
import { AiMarkdownContent } from '../components/ai/AiMarkdownContent'
import { ConversationListPanel } from '../components/chat/ConversationListPanel'
import { ConversationMediaPanel } from '../components/chat/ConversationMediaPanel'
import { E2eePinModal, E2eeSafetyModal } from '../components/chat/E2eeModals'
import { ForwardDialog } from '../components/chat/ForwardDialog'
import { GroupInfoModal } from '../components/chat/GroupInfoModal'
import { MessageBubble } from '../components/chat/MessageBubble'
import { MessageSearchPanel } from '../components/chat/MessageSearchPanel'
import { PinnedPanel } from '../components/chat/PinnedPanel'
import { PresenceDot } from '../components/chat/PresenceDot'
import { Button } from '../components/ui/Button'
import { Alert, Spinner } from '../components/ui/Feedback'
import { imageViewer, type ViewerImageItem } from '../stores/imageViewerStore'
import { toast } from '../stores/toastStore'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { timeAgo } from '../lib/format'
import {
  ACCEPT_FILE,
  ACCEPT_IMAGE,
  ACCEPT_VIDEO,
  detectMediaKind,
  formatFileSize,
  getFileBadge,
  resolveFileMimeType,
  validateMediaFile,
} from '../lib/mediaValidation'
import {
  encryptFileToCenc,
  type EncryptedAttachmentMeta,
} from '../lib/e2eeCrypto'
import { e2eeManager } from '../lib/e2eeManager'
import { useDecryptedMessage } from '../hooks/useE2eeDecryption'
import { appendMessageToCache, removeOptimisticMessageFromCache, replaceMessageInCache } from '../lib/messageCache'
import { sendTyping } from '../lib/chatConnection'
import { generateUuid } from '../lib/uuid'
import { useAuthStore } from '../stores/authStore'
import { useE2eeStore } from '../stores/e2eeStore'
import { EMPTY_TYPING_IDS, useTypingStore } from '../stores/typingStore'

const E2EE_MAX_MEDIA_BYTES = 50 * 1024 * 1024 // 50 MB (khớp E2eeRules.MaxEncryptedMediaBytes)

interface PendingAttachment {
  id: string
  url: string
  thumbnailUrl: string | null
  resourceType: MediaResourceType
  mimeType: string
  originalFilename: string | null
  sizeBytes: number
  durationSeconds: number | null
  e2eeMeta?: EncryptedAttachmentMeta
}

/** Các lựa chọn tắt thông báo — khoá phải khớp `MuteRules` ở backend. */
const MUTE_OPTIONS: { duration: MuteDuration; label: string }[] = [
  { duration: 'Off', label: 'chat.mute_off' },
  { duration: 'OneHour', label: 'chat.mute_1h' },
  { duration: 'EightHours', label: 'chat.mute_8h' },
  { duration: 'OneWeek', label: 'chat.mute_1w' },
  { duration: 'Forever', label: 'chat.mute_forever' },
]

/** Đồng hồ cho throttle "đang nhập" — tách ngoài component để không bị coi là gọi trong render. */
function currentTimeMs(): number {
  return Date.now()
}

/** Khung chat 1–1 & nhóm (Split-Pane trên Desktop, toàn màn hình trên Mobile). */
export function ChatPage() {
  const { conversationId } = useParams<{ conversationId: string }>()

  // Đổi hội thoại → remount để xoá trạng thái soạn thảo (trả lời/sửa/nháp) của hội thoại cũ.
  return (
    <div className="flex h-full min-h-0 overflow-hidden bg-[#F7F8FC] dark:bg-[#0B0F1A]">
      <ConversationListPanel
        activeConversationId={conversationId}
        className="hidden lg:flex lg:w-[340px] lg:shrink-0 lg:border-r lg:border-slate-200/80 dark:lg:border-slate-800"
      />
      <div className="flex h-full min-h-0 min-w-0 flex-1 flex-col overflow-hidden">
        <ChatPageView key={conversationId} />
      </div>
    </div>
  )
}

function ChatPageView() {
  const { t, i18n } = useTranslation()
  const { conversationId } = useParams<{ conversationId: string }>()
  const navigate = useNavigate()
  const me = useAuthStore((state) => state.user)
  const e2eeStatus = useE2eeStore((state) => state.status)
  const queryClient = useQueryClient()
  const [searchParams] = useSearchParams()
  const loadedFocusRef = useRef<string | null>(null)

  /** Hiện lỗi nghiệp vụ từ backend bằng chuỗi đã dịch (AGENTS.md mục 3). */
  const showError = (error: unknown) => {
    const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
    toast.error(translateErrorCode(t, code))
  }

  // Bắt đầu gọi thoại/video trong hội thoại này rồi sang màn hình gọi.
  const startCall = useMutation({
    mutationFn: (type: CallType) => callsApi.start({ conversationId: conversationId!, type }),
    onSuccess: (call) => navigate(`/calls/${call.id}`),
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    }
  })

  const [draft, setDraft] = useState('')
  const [pendingAttachment, setPendingAttachment] = useState<PendingAttachment | null>(null)
  const [uploading, setUploading] = useState(false)
  // NC Ưu tiên 2: đang trả lời tin nào / đang sửa tin nào / tin đang được làm nổi bật khi nhảy tới.
  const [replyTo, setReplyTo] = useState<ChatMessage | null>(null)
  const [editing, setEditing] = useState<ChatMessage | null>(null)
  const [editingAttachments, setEditingAttachments] = useState<EncryptedAttachmentMeta[]>([])
  const [safetyModalOpen, setSafetyModalOpen] = useState(false)
  const [highlightedId, setHighlightedId] = useState<string | null>(null)
  // NC Ưu tiên 2 — Đợt B: panel ghim, tìm kiếm, chuyển tiếp, tắt thông báo, chế độ ngữ cảnh.
  const [pinnedOpen, setPinnedOpen] = useState(false)
  const [mediaOpen, setMediaOpen] = useState(false)
  const [headerMenuOpen, setHeaderMenuOpen] = useState(false)
  const [muteOpen, setMuteOpen] = useState(false)
  const [searchOpen, setSearchOpen] = useState(false)
  const [groupInfoOpen, setGroupInfoOpen] = useState(false)
  const [confirmingBlock, setConfirmingBlock] = useState(false)
  const [summaryModalOpen, setSummaryModalOpen] = useState(false)
  const [summaryData, setSummaryData] = useState<SummarizeConversationResponse | null>(null)
  const [summaryErrorCode, setSummaryErrorCode] = useState<string | null>(null)
  const [summarizing, setSummarizing] = useState(false)
  /** Từ khoá đang được tô sáng trong nội dung tin (sau khi mở từ kết quả tìm kiếm). */
  const [searchTerm, setSearchTerm] = useState('')
  const [forwarding, setForwarding] = useState<ChatMessage | null>(null)
  const [context, setContext] = useState<{ targetId: string; data: MessageContext } | null>(null)
  const headerMenuRef = useRef<HTMLDivElement | null>(null)
  const imageInputRef = useRef<HTMLInputElement | null>(null)
  const videoInputRef = useRef<HTMLInputElement | null>(null)
  const documentInputRef = useRef<HTMLInputElement | null>(null)
  const draftInputRef = useRef<HTMLInputElement | null>(null)
  const scrollContainerRef = useRef<HTMLDivElement | null>(null)
  const messageListRef = useRef<HTMLUListElement | null>(null)
  const bottomRef = useRef<HTMLDivElement | null>(null)
  const initialScrolledRef = useRef(false)
  const prevLastMessageIdRef = useRef<string | undefined>(undefined)
  const isNearBottomRef = useRef(true)
  const isFetchingOlderRef = useRef(false)
  const clearedManualUnreadRef = useRef<string | null>(null)

  const conversationQuery = useQuery({
    queryKey: ['conversation', conversationId],
    queryFn: () => conversationsApi.get(conversationId!),
    enabled: Boolean(conversationId),
  })

  // Đồng bộ khóa E2EE của hội thoại ngay khi mở khung chat (trao phong bì thành viên mới / xoay khóa nếu có người rời).
  useEffect(() => {
    if (conversationId && e2eeStatus === 'ready' && conversationQuery.data) {
      void e2eeManager.syncConversationKeys(conversationId)
    }
  }, [conversationId, conversationQuery.data, e2eeStatus])

  // Đóng menu tùy chọn header khi bấm ra ngoài hoặc nhấn phím Escape.
  useEffect(() => {
    if (!headerMenuOpen) {
      return
    }
    const handlePointerDown = (event: MouseEvent) => {
      if (headerMenuRef.current && !headerMenuRef.current.contains(event.target as Node)) {
        setHeaderMenuOpen(false)
        setMuteOpen(false)
      }
    }
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setHeaderMenuOpen(false)
        setMuteOpen(false)
      }
    }
    document.addEventListener('mousedown', handlePointerDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('mousedown', handlePointerDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [headerMenuOpen])

  const messagesQuery = useInfiniteQuery({
    queryKey: ['messages', conversationId],
    queryFn: ({ pageParam }) =>
      conversationsApi.messages(conversationId!, { before: pageParam, limit: 30 }),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => (last.hasMore && last.nextCursor ? last.nextCursor : undefined),
    enabled: Boolean(conversationId),
  })

  // NC Ưu tiên 2: danh sách ghim (cập nhật real-time qua PinnedMessagesChanged) + thao tác.
  const pinnedQuery = useQuery({
    queryKey: ['pinned', conversationId],
    queryFn: () => conversationsApi.pinned(conversationId!),
    enabled: Boolean(conversationId),
  })
  const pinnedMessages = pinnedQuery.data?.pinned ?? []
  const pinnedIds = new Set(pinnedMessages.map((item) => item.message.id))

  const pinMutation = useMutation({
    mutationFn: (payload: { messageId: string; pinned: boolean }) =>
      payload.pinned
        ? conversationsApi.unpin(conversationId!, payload.messageId)
        : conversationsApi.pin(conversationId!, payload.messageId),
    onSuccess: (data) => {
      queryClient.setQueryData(['pinned', conversationId], data)
    },
    onError: showError,
  })

  const muteMutation = useMutation({
    mutationFn: (duration: MuteDuration) => conversationsApi.mute(conversationId!, duration),
    onSuccess: (state) => {
      queryClient.setQueryData<Conversation>(['conversation', conversationId], (old) =>
        old ? { ...old, isMuted: state.isMuted, mutedUntil: state.mutedUntil } : old,
      )
      queryClient.invalidateQueries({ queryKey: ['conversations'] })
      setMuteOpen(false)
      setHeaderMenuOpen(false)
    },
    onError: showError,
  })

  // Mở khung chat từ kết quả tìm kiếm toàn bộ (`/messages/{id}?focus={messageId}&q={query}`).
  useEffect(() => {
    const focus = searchParams.get('focus')
    const term = searchParams.get('q') ?? ''
    // Mỗi tin chỉ nạp ngữ cảnh một lần; KHÔNG xoá `focus` khỏi URL trong lúc fetch vì cleanup
    // của effect sẽ huỷ kết quả (lỗi thật gặp khi kiểm chứng 2026-11-20).
    if (!focus || !conversationId || loadedFocusRef.current === focus) {
      return
    }

    loadedFocusRef.current = focus
    // KHÔNG cleanup/huỷ fetch: StrictMode ở dev chạy effect 2 lần (setup → cleanup → setup),
    // nếu huỷ theo cleanup thì lần chạy lại bị chặn bởi loadedFocusRef và ngữ cảnh không bao giờ hiện
    // (lỗi thật gặp khi kiểm chứng 2026-11-20). Cập nhật state sau khi unmount là vô hại.
    const loadContext = async () => {
      try {
        const data = await conversationsApi.context(conversationId, focus, 31)
        setContext({ targetId: focus, data })
        setHighlightedId(focus)
        // Tô sáng đúng từ khoá người dùng đã tìm (không phân biệt dấu/hoa-thường).
        setSearchTerm(term)
        window.setTimeout(() => {
          document.getElementById(`message-${focus}`)?.scrollIntoView({ block: 'center' })
        }, 120)
      } catch {
        // Tin không còn (bị xoá cứng) → mở khung chat bình thường.
      }
    }

    void loadContext()
  }, [conversationId, searchParams])

  // Mỗi trang là "mới nhất trước" và các trang đi ngược thời gian → đảo lại để hiển thị cũ → mới.
  const messages: ChatMessage[] = [...(messagesQuery.data?.pages ?? [])]
    .flatMap((page) => page.items)
    .slice()
    .reverse()

  // Chỉ tự cuộn xuống khi mới mở hội thoại (sau khi đã render xong danh sách) hoặc khi có tin MỚI NHẤT thay đổi.
  // Không cuộn khi tải tin cũ hơn ("Tải tin cũ hơn") hoặc khi đang xem ngữ cảnh tìm kiếm (?focus=...).
  const lastMessageId = messages[messages.length - 1]?.id
  const hasConversationReady = !conversationQuery.isLoading && Boolean(conversationQuery.data)
  const isContextMode = Boolean(context) || Boolean(searchParams.get('focus'))

  const scrollToBottom = useCallback(() => {
    const container = scrollContainerRef.current
    if (container) {
      container.scrollTop = container.scrollHeight
    } else {
      bottomRef.current?.scrollIntoView({ block: 'end' })
    }
  }, [])

  useEffect(() => {
    isFetchingOlderRef.current = messagesQuery.isFetchingNextPage
  }, [messagesQuery.isFetchingNextPage])

  useLayoutEffect(() => {
    if (!hasConversationReady || !lastMessageId || isContextMode) {
      return
    }

    const isInitial = !initialScrolledRef.current
    const hasNewLatest = prevLastMessageIdRef.current !== lastMessageId
    prevLastMessageIdRef.current = lastMessageId

    if (!isInitial && !hasNewLatest) {
      return
    }

    initialScrolledRef.current = true
    isNearBottomRef.current = true
    scrollToBottom()
    const frame = window.requestAnimationFrame(scrollToBottom)
    return () => window.cancelAnimationFrame(frame)
  }, [hasConversationReady, isContextMode, lastMessageId, scrollToBottom])

  // Khi ảnh Cloudinary vừa tải xong làm danh sách dài ra, giữ khung chat bám đáy nếu người dùng đang ở cuối.
  useEffect(() => {
    const listEl = messageListRef.current
    if (!hasConversationReady || isContextMode || !listEl || typeof ResizeObserver === 'undefined') {
      return
    }

    const observer = new ResizeObserver(() => {
      if (isNearBottomRef.current && !isFetchingOlderRef.current) {
        scrollToBottom()
      }
    })
    observer.observe(listEl)
    return () => observer.disconnect()
  }, [hasConversationReady, isContextMode, lastMessageId, scrollToBottom])

  const handleScrollContainer = (event: React.UIEvent<HTMLDivElement>) => {
    const el = event.currentTarget
    isNearBottomRef.current = el.scrollHeight - el.scrollTop - el.clientHeight < 120
  }

  // --- NC GĐ 7: "đang nhập" ---
  // ⚠️ Selector phải trả về CÙNG một tham chiếu khi không có ai gõ. Viết `?? []` ở đây
  // từng làm React render vô hạn ("Maximum update depth exceeded", lỗi thật 2026-11-17).
  const typingUserIds = useTypingStore(
    (state) =>
      (conversationId ? state.byConversation[conversationId] : undefined) ?? EMPTY_TYPING_IDS,
  )
  const typingUsers = typingUserIds.filter((id) => id !== me?.id)

  const typingStopTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  const lastTypingSentAtRef = useRef(0)

  const stopTyping = () => {
    if (typingStopTimerRef.current) {
      clearTimeout(typingStopTimerRef.current)
      typingStopTimerRef.current = null
    }
    lastTypingSentAtRef.current = 0
    if (conversationId) {
      void sendTyping(conversationId, false)
    }
  }

  /** Gõ → báo "đang nhập" (throttle 3 giây); ngừng 5 giây thì tự báo ngừng. */
  const notifyTyping = () => {
    if (!conversationId) {
      return
    }

    const now = currentTimeMs()
    if (now - lastTypingSentAtRef.current > 3000) {
      lastTypingSentAtRef.current = now
      void sendTyping(conversationId, true)
    }

    if (typingStopTimerRef.current) {
      clearTimeout(typingStopTimerRef.current)
    }
    typingStopTimerRef.current = setTimeout(stopTyping, 5000)
  }

  useEffect(() => {
    // Rời khung chat khi vẫn đang gõ → báo ngừng để người kia không thấy "đang nhập" treo.
    return () => {
      if (typingStopTimerRef.current) {
        clearTimeout(typingStopTimerRef.current)
      }
      if (conversationId) {
        void sendTyping(conversationId, false)
      }
    }
  }, [conversationId])

  // --- NC GĐ 7: đánh dấu đã đọc (server chỉ tiến mốc, gọi lặp lại vô hại) ---
  const lastMarkedReadRef = useRef<string | null>(null)
  const newestMessageIdRef = useRef<string | null>(null)

  useEffect(() => {
    newestMessageIdRef.current = lastMessageId ?? null
  }, [lastMessageId])

  const markRead = useCallback(
    async (messageId: string) => {
      if (
        !conversationId ||
        messageId.startsWith('optimistic-') ||
        lastMarkedReadRef.current === messageId
      ) {
        return
      }

      lastMarkedReadRef.current = messageId
      try {
        await conversationsApi.markRead(conversationId, messageId)
        queryClient.invalidateQueries({ queryKey: ['conversations'] })
        queryClient.invalidateQueries({ queryKey: ['conversation', conversationId] })
      } catch {
        // Mất mạng: lần mở khung chat/quay lại tab kế tiếp sẽ đánh dấu lại.
        if (lastMarkedReadRef.current === messageId) {
          lastMarkedReadRef.current = null
        }
      }
    },
    [conversationId, queryClient],
  )

  // Đang mở khung chat và tab hiển thị → tin mới nhất được coi là đã đọc.
  useEffect(() => {
    if (lastMessageId && document.visibilityState === 'visible') {
      void markRead(lastMessageId)
    }
  }, [lastMessageId, markRead])

  // Khi mở cuộc trò chuyện được đánh dấu chưa đọc thủ công (kể cả unreadCount = 0) → tự xóa cờ.
  const isMarkedUnread = conversationQuery.data?.isMarkedUnread ?? false
  useEffect(() => {
    if (
      conversationId &&
      isMarkedUnread &&
      document.visibilityState === 'visible' &&
      clearedManualUnreadRef.current !== conversationId
    ) {
      clearedManualUnreadRef.current = conversationId
      void conversationsApi
        .setUnread(conversationId, false)
        .then(() => {
          void queryClient.invalidateQueries({ queryKey: ['conversations'] })
          void queryClient.invalidateQueries({ queryKey: ['conversation', conversationId] })
        })
        .catch(() => {
          if (clearedManualUnreadRef.current === conversationId) {
            clearedManualUnreadRef.current = null
          }
        })
    }
  }, [conversationId, isMarkedUnread, queryClient])

  // Quay lại tab sau khi tab bị ẩn → đánh dấu các tin đến trong lúc ẩn.
  useEffect(() => {
    const onVisibilityChange = () => {
      const newest = newestMessageIdRef.current
      if (document.visibilityState === 'visible' && newest) {
        void markRead(newest)
      }
    }

    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => document.removeEventListener('visibilitychange', onVisibilityChange)
  }, [markRead])

  // Chi tiết hội thoại đang mở: chỉ giữ trạng thái "đang sửa" khi tin còn tồn tại và chưa bị thu hồi.
  const activeEditing = editing
    ? (messages.find((message) => message.id === editing.id && message.deletedAt === null) ?? null)
    : null

  const sendMutation = useMutation({
    mutationFn: async (payload: {
      clientMessageId: string
      content: string
      mediaIds: string[]
      attachment?: PendingAttachment | null
      replySnapshot?: ChatMessage | null
    }) => {
      const attachments: EncryptedAttachmentMeta[] = payload.attachment?.e2eeMeta
        ? [payload.attachment.e2eeMeta]
        : []
      const encryptedContent = await e2eeManager.encryptMessage(conversationId!, {
        text: payload.content,
        attachments,
      })

      return conversationsApi.send(conversationId!, {
        // clientMessageId sinh ở client để chống trùng khi mất mạng (idempotent phía server).
        clientMessageId: payload.clientMessageId,
        content: encryptedContent,
        mediaIds: payload.mediaIds,
        replyToMessageId: payload.replySnapshot?.id ?? null,
        isEncrypted: true,
      })
    },
    onMutate: (variables) => {
      const prevDraft = draft
      const prevAttachment = pendingAttachment
      const prevReply = replyTo

      // Xoá ô nhập và hiện tin tạm ngay lập tức (Optimistic UI) để người dùng nhắn tiếp không phải chờ.
      setDraft('')
      setPendingAttachment(null)
      setReplyTo(null)

      const replyMember = variables.replySnapshot
        ? conversationQuery.data?.members.find((m) => m.userId === variables.replySnapshot!.senderId)
        : undefined

      const optimisticMessage: ChatMessage = {
        id: `optimistic-${variables.clientMessageId}`,
        conversationId: conversationId!,
        senderId: me?.id ?? '',
        type: variables.attachment
          ? variables.attachment.resourceType
          : 'Text',
        content: variables.content.length > 0 ? variables.content : null,
        isEncrypted: false,
        attachments: variables.attachment
          ? [
              {
                mediaId: variables.attachment.id,
                url: variables.attachment.url,
                thumbnailUrl: variables.attachment.thumbnailUrl,
                width: null,
                height: null,
                resourceType: variables.attachment.resourceType,
                mimeType: variables.attachment.mimeType,
                originalFilename: variables.attachment.originalFilename,
                sizeBytes: variables.attachment.sizeBytes,
                durationSeconds: variables.attachment.durationSeconds,
                isEncrypted: false,
              },
            ]
          : [],
        clientMessageId: variables.clientMessageId,
        createdAt: new Date().toISOString(),
        replyTo: variables.replySnapshot
          ? {
              messageId: variables.replySnapshot.id,
              senderId: variables.replySnapshot.senderId,
              senderDisplayName: replyMember?.displayName || replyMember?.userName || '',
              contentPreview: variables.replySnapshot.isEncrypted
                ? variables.replySnapshot.content ?? null
                : (variables.replySnapshot.content?.trim().replace(/\r?\n/g, ' ').slice(0, 120) ?? null),
              type: variables.replySnapshot.type,
              isDeleted: variables.replySnapshot.deletedAt !== null,
              isEncrypted: Boolean(variables.replySnapshot.isEncrypted),
            }
          : null,
        forwardedFrom: null,
        editedAt: null,
        deletedAt: null,
        reactions: [],
      }

      appendMessageToCache(queryClient, optimisticMessage)
      return { prevDraft, prevAttachment, prevReply }
    },
    onSuccess: (message) => {
      // Thay thế tin tạm bằng dữ liệu chuẩn từ server (bỏ refetch lại cả trang messages).
      appendMessageToCache(queryClient, message)
      queryClient.invalidateQueries({ queryKey: ['conversations'] })
      if (message.attachments.length > 0) {
        queryClient.invalidateQueries({ queryKey: ['conversation-media', conversationId] })
      }
    },
    onError: (error, variables, context) => {
      if (conversationId) {
        removeOptimisticMessageFromCache(queryClient, conversationId, variables.clientMessageId)
      }
      if (context) {
        setDraft((current) => (current.length === 0 ? context.prevDraft : current))
        setPendingAttachment((current) => current ?? context.prevAttachment)
        setReplyTo((current) => current ?? context.prevReply)
      }
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  // --- NC Ưu tiên 2: sửa / thu hồi / cảm xúc ---
  const editMutation = useMutation({
    mutationFn: async (payload: {
      message: ChatMessage
      content: string
      attachments: EncryptedAttachmentMeta[]
    }) => {
      const encryptedContent = await e2eeManager.encryptMessage(conversationId!, {
        text: payload.content,
        attachments: payload.attachments,
      })
      return conversationsApi.edit(conversationId!, payload.message.id, encryptedContent, true)
    },
    onSuccess: (updated) => {
      replaceMessageInCache(queryClient, updated)
      queryClient.invalidateQueries({ queryKey: ['conversations'] })
      queryClient.invalidateQueries({ queryKey: ['conversation-media', conversationId] })
      setDraft('')
      setEditing(null)
      setEditingAttachments([])
    },
    onError: showError,
  })

  const recallMutation = useMutation({
    mutationFn: (message: ChatMessage) => conversationsApi.recall(conversationId!, message.id),
    onSuccess: (updated) => {
      replaceMessageInCache(queryClient, updated)
      queryClient.invalidateQueries({ queryKey: ['conversations'] })
      queryClient.invalidateQueries({ queryKey: ['conversation-media', conversationId] })
      // Huỷ trạng thái soạn thảo nếu đang trả lời/sửa chính tin vừa thu hồi.
      if (replyTo?.id === updated.id) {
        setReplyTo(null)
      }
      if (editing?.id === updated.id) {
        setEditing(null)
        setDraft('')
      }
    },
    onError: showError,
  })

  const reactionMutation = useMutation({
    mutationFn: (payload: { message: ChatMessage; reaction: string }) => {
      const mine = payload.message.reactions.some(
        (reaction) => reaction.reaction === payload.reaction && reaction.reactedByMe,
      )
      return mine
        ? conversationsApi.removeReaction(conversationId!, payload.message.id, payload.reaction)
        : conversationsApi.addReaction(conversationId!, payload.message.id, payload.reaction)
    },
    onSuccess: (updated) => {
      replaceMessageInCache(queryClient, updated)
    },
    onError: showError,
  })

  const handleAttachment = async (files: FileList | null, kind: MediaResourceType) => {
    const file = files?.[0]
    if (!file) {
      return
    }

    const resolvedMime = resolveFileMimeType(file)
    const detectedKind = detectMediaKind(resolvedMime)
    if (!detectedKind || detectedKind !== kind) {
      const validation = validateMediaFile(file, [kind])
      toast.error(t(!validation.ok ? validation.errorKey : 'errors.VALIDATION_FAILED'))
      return
    }
    if (file.size <= 0) {
      toast.error(t('errors.VALIDATION_FAILED'))
      return
    }
    if (file.size > E2EE_MAX_MEDIA_BYTES) {
      toast.error(t('e2ee.media_too_large'))
      return
    }

    setUploading(true)
    try {
      const { encryptedFile, keyBase64, ivBase64 } = await encryptFileToCenc(file)
      // Xin chữ ký resourceType 'File' để Cloudinary cho phép tải tệp nhị phân .cenc (raw)
      const signature = await mediaApi.getSignature('Message', 'File')
      const uploaded = await mediaApi.upload(signature, encryptedFile, {
        isEncrypted: true,
        resourceType: kind,
      })
      const asset = await mediaApi.register({
        providerPublicId: uploaded.providerPublicId,
        url: uploaded.url,
        thumbnailUrl: null,
        mimeType: 'application/octet-stream',
        sizeBytes: uploaded.sizeBytes,
        width: null,
        height: null,
        context: 'Message',
        resourceType: kind,
        originalFilename: 'encrypted.cenc',
        durationSeconds: null,
        isEncrypted: true,
      })

      const localPreviewUrl = URL.createObjectURL(file)
      const e2eeMeta: EncryptedAttachmentMeta = {
        mediaId: asset.id,
        key: keyBase64,
        iv: ivBase64,
        mimeType: resolvedMime,
        name: file.name,
        size: file.size,
        resourceType: kind,
      }
      e2eeManager.seedLocalDecryptedPreview(asset.id, localPreviewUrl, e2eeMeta)

      setPendingAttachment({
        id: asset.id,
        url: localPreviewUrl,
        thumbnailUrl: kind === 'Image' ? localPreviewUrl : null,
        resourceType: kind,
        mimeType: resolvedMime,
        originalFilename: file.name,
        sizeBytes: file.size,
        durationSeconds: null,
        e2eeMeta,
      })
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
      if (kind === 'File' && documentInputRef.current) {
        documentInputRef.current.value = ''
      }
    }
  }

  /** Bắt đầu phản hồi / sửa; huỷ trạng thái soạn thảo. */
  const startReply = (message: ChatMessage) => {
    setEditing(null)
    setEditingAttachments([])
    setReplyTo(message)
    draftInputRef.current?.focus()
  }

  const startEdit = (message: ChatMessage) => {
    setReplyTo(null)
    setEditing(message)
    if (message.isEncrypted) {
      setDraft('')
      setEditingAttachments([])
      void e2eeManager.decryptMessage(conversationId!, message.content, true).then((dec) => {
        setDraft(dec.text)
        setEditingAttachments(dec.attachments)
        draftInputRef.current?.focus()
      })
    } else {
      setEditingAttachments([])
      setDraft(message.content ?? '')
      draftInputRef.current?.focus()
    }
  }

  const cancelComposerAction = () => {
    setReplyTo(null)
    if (editing) {
      setEditing(null)
      setEditingAttachments([])
      setDraft('')
    }
  }

  const confirmRecall = (message: ChatMessage) => {
    if (window.confirm(t('chat.recall_confirm'))) {
      recallMutation.mutate(message)
    }
  }

  /**
   * Nhảy tới một tin (từ trích dẫn hoặc kết quả tìm kiếm): cuộn nếu đã có trong DOM, ngược lại
   * tải **cửa sổ ngữ cảnh** quanh tin đó và hiện chế độ ngữ cảnh (không phải tải ngược nhiều trang).
   */
  const jumpToMessage = async (messageId: string) => {
    const scrollTo = () => {
      const element = document.getElementById(`message-${messageId}`)
      if (!element) {
        return false
      }

      element.scrollIntoView({ block: 'center', behavior: 'smooth' })
      setHighlightedId(messageId)
      window.setTimeout(() => setHighlightedId(null), 2500)
      return true
    }

    if (scrollTo()) {
      return
    }

    try {
      const data = await conversationsApi.context(conversationId!, messageId, 31)
      setContext({ targetId: messageId, data })
      setHighlightedId(messageId)
      window.setTimeout(() => {
        document.getElementById(`message-${messageId}`)?.scrollIntoView({ block: 'center' })
      }, 120)
      window.setTimeout(() => setHighlightedId(null), 3000)
    } catch (error) {
      showError(error)
    }
  }

  const pickSearchResult = (result: MessageSearchResult, query: string) => {
    setSearchOpen(false)
    setSearchTerm(query)
    if (result.conversationId === conversationId) {
      void jumpToMessage(result.messageId)
      return
    }

    navigate(
      `/messages/${result.conversationId}?focus=${result.messageId}&q=${encodeURIComponent(query)}`,
    )
  }

  const submit = () => {
    const content = draft.trim()
    const mediaIds = pendingAttachment ? [pendingAttachment.id] : []

    if (content.length === 0 && mediaIds.length === 0) {
      return
    }

    if (e2eeStatus !== 'ready') {
      toast.error(t('e2ee.unlock_required_to_send'))
      return
    }

    // Gửi xong thì không còn "đang nhập" nữa.
    stopTyping()

    // Đang sửa: chỉ đổi nội dung, không tạo tin mới (NC Ưu tiên 2).
    if (activeEditing) {
      editMutation.mutate({ message: activeEditing, content, attachments: editingAttachments })
      return
    }

    sendMutation.mutate({
      clientMessageId: generateUuid(),
      content,
      mediaIds,
      attachment: pendingAttachment,
      replySnapshot: replyTo,
    })
  }

  const invalidateAfterBlockChange = () => {
    void queryClient.invalidateQueries({ queryKey: ['conversation', conversationId] })
    void queryClient.invalidateQueries({ queryKey: ['conversations'] })
    void queryClient.invalidateQueries({ queryKey: ['blocked-users'] })
    void queryClient.invalidateQueries({ queryKey: ['friendships'] })
    void queryClient.invalidateQueries({ queryKey: ['public-profile'] })
    void queryClient.invalidateQueries({ queryKey: ['feed'] })
  }

  const blockPeerMutation = useMutation({
    mutationFn: (targetUserId: string) => blocksApi.block(targetUserId),
    onSuccess: () => {
      setConfirmingBlock(false)
      toast.success(t('social.blocked_toast'))
      invalidateAfterBlockChange()
    },
    onError: showError,
  })

  const unblockPeerMutation = useMutation({
    mutationFn: (targetUserId: string) => blocksApi.unblock(targetUserId),
    onSuccess: () => {
      toast.success(t('social.unblocked_toast'))
      invalidateAfterBlockChange()
    },
    onError: showError,
  })

  const openSummary = async () => {
    if (!conversationId) return
    setSummaryModalOpen(true)
    setSummaryErrorCode(null)
    setSummarizing(true)
    try {
      const res = await aiApi.summarizeConversation(conversationId, {
        messageCount: 30,
        language: i18n.language,
      })
      setSummaryData(res)
    } catch (error) {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      const hasEncrypted = visibleMessages.some((m) => m.isEncrypted)
      setSummaryErrorCode(
        code === 'AI_NO_MESSAGES_TO_SUMMARIZE' && hasEncrypted ? 'E2EE_SUMMARY_DISABLED' : code,
      )
    } finally {
      setSummarizing(false)
    }
  }

  if (conversationQuery.isLoading) {
    return (
      <div className="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
        <Spinner /> {t('social.loading')}
      </div>
    )
  }

  if (conversationQuery.isError || !conversationQuery.data) {
    return <Alert variant="error">{t('chat.not_found')}</Alert>
  }

  const conversation = conversationQuery.data
  const isGroup = conversation.type === 'Group'
  const isMuted = conversation.isMuted
  const isBlockedByMe = !isGroup && Boolean(conversation.isBlockedByMe)
  const isBlockedByPeer = !isGroup && Boolean(conversation.isBlockedByPeer)
  const isConversationBlocked = isBlockedByMe || isBlockedByPeer
  // Chế độ ngữ cảnh (mở từ kết quả tìm kiếm): hiển thị cửa sổ quanh tin đích thay cho lịch sử cuộn.
  const visibleMessages = context ? context.data.items : messages
  const peer = isGroup ? undefined : conversation.members.find((member) => member.userId !== me?.id)
  const peerName = isGroup
    ? conversation.title || t('chat.group')
    : peer?.displayName || peer?.userName || t('chat.title')

  // --- NC GĐ 7: "đang nhập" hiển thị NGAY TRÊN KHUNG NHẬP (không thay dòng trạng thái ở tiêu đề) ---
  const typingNames = typingUsers
    .map((userId) => {
      const member = conversation.members.find((item) => item.userId === userId)
      return member?.displayName || member?.userName || ''
    })
    .filter((name) => name.length > 0)

  const typingText = isGroup
    ? typingNames.length === 1
      ? `${typingNames[0]} ${t('chat.typing')}`
      : typingNames.length > 1
        ? `${typingNames.slice(0, 3).join(', ')}${
            typingNames.length > 3
              ? ` ${t('chat.and_more', { count: typingNames.length - 3 })}`
              : ''
          } ${t('chat.typing_many')}`
        : typingUsers.length > 0
          ? t('chat.typing_many')
          : ''
    : typingUsers.length > 0
      ? `${peerName} ${t('chat.typing')}`
      : ''

  const presenceLabel = peer?.isOnline ? t('chat.online') : t('chat.offline')
  const onlineMemberCount = conversation.members.filter((member) => member.isOnline).length
  // Tiêu đề chỉ còn trạng thái presence; "đang nhập" đã chuyển xuống trên khung nhập.
  const peerStatus = !peer
    ? null
    : peer.isOnline
      ? t('chat.online')
      : peer.lastSeenAt
        ? t('chat.last_seen', { time: timeAgo(peer.lastSeenAt, i18n.language) })
        : t('chat.offline')

  // NC GĐ 7: "Đã gửi"/"Đã đọc"/"Đã xem bởi <tên>" chỉ hiện dưới tin CUỐI của chính mình.
  const lastOwnMessage = [...messages].reverse().find((message) => message.senderId === me?.id)
  const peerHasRead =
    !isGroup &&
    peer?.lastReadAt !== null &&
    peer?.lastReadAt !== undefined &&
    lastOwnMessage !== undefined &&
    Date.parse(peer.lastReadAt) >= Date.parse(lastOwnMessage.createdAt)

  // Nhóm: liệt kê TÊN người đã đọc (mốc đọc là mốc mới nhất của từng người).
  const groupSeenNames =
    isGroup && lastOwnMessage
      ? conversation.members
          .filter((member) => {
            if (member.userId === me?.id || member.lastReadAt === null) {
              return false
            }
            return Date.parse(member.lastReadAt) >= Date.parse(lastOwnMessage.createdAt)
          })
          .sort((first, second) => Date.parse(first.lastReadAt ?? '') - Date.parse(second.lastReadAt ?? ''))
          .map((member) => member.displayName || member.userName)
          .filter((name) => name.length > 0)
      : []

  const lastOwnStatus = !lastOwnMessage
    ? null
    : lastOwnMessage.id.startsWith('optimistic-')
      ? t('chat.sending')
      : isGroup
        ? groupSeenNames.length === 0
          ? t('chat.sent')
          : `${t('chat.seen_by')} ${groupSeenNames.slice(0, 3).join(', ')}${
              groupSeenNames.length > 3
                ? ` ${t('chat.and_more', { count: groupSeenNames.length - 3 })}`
                : ''
            }`
        : peerHasRead
          ? t('chat.read')
          : t('chat.sent')

  // Khi danh sách bị rút gọn, rê chuột vào thấy đầy đủ tên.
  const lastOwnStatusTitle =
    isGroup && groupSeenNames.length > 3
      ? `${t('chat.seen_by')} ${groupSeenNames.join(', ')}`
      : undefined

  const openChatImage = async (
    mediaId: string,
    fallbackUrl: string,
    fallbackMessage: ChatMessage,
  ) => {
    const imageMessages = visibleMessages.filter(
      (message) => message.deletedAt === null && message.attachments.length > 0,
    )
    const resolvedItems: (ViewerImageItem & { mediaId: string })[] = []

    for (const message of imageMessages) {
      const imgAtts = message.attachments.filter(
        (attachment) => attachment.resourceType !== 'Video' && attachment.resourceType !== 'File',
      )
      if (imgAtts.length === 0) continue

      const sender = conversation.members.find((member) => member.userId === message.senderId)
      const name = sender?.displayName || sender?.userName || ''
      const dec = message.isEncrypted
        ? await e2eeManager.decryptMessage(conversation.id, message.content, true)
        : null
      const caption = dec ? (dec.failed ? null : dec.text || null) : message.content

      for (const attachment of imgAtts) {
        let finalUrl = attachment.url
        if (attachment.isEncrypted) {
          if (attachment.mediaId === mediaId && fallbackMessage.id === message.id) {
            finalUrl = fallbackUrl
          } else {
            const meta =
              dec?.attachments.find((a) => a.mediaId === attachment.mediaId) ??
              e2eeManager.getCachedAttachmentMeta(attachment.mediaId)
            if (!meta) continue
            try {
              finalUrl = await e2eeManager.resolveEncryptedMediaUrl(
                attachment.mediaId,
                attachment.url,
                meta,
              )
            } catch {
              continue
            }
          }
        }
        resolvedItems.push({
          mediaId: attachment.mediaId,
          url: finalUrl,
          caption,
          senderName: name,
          createdAt: message.createdAt,
          messageId: message.id,
        })
      }
    }

    const startIndex = resolvedItems.findIndex(
      (item) => item.mediaId === mediaId && item.messageId === fallbackMessage.id,
    )
    if (startIndex >= 0) {
      imageViewer.openGallery(resolvedItems, startIndex, (targetId) => {
        void jumpToMessage(targetId)
      })
      return
    }
    const sender = conversation.members.find((member) => member.userId === fallbackMessage.senderId)
    const fallbackDec = fallbackMessage.isEncrypted
      ? await e2eeManager.decryptMessage(conversation.id, fallbackMessage.content, true)
      : null
    imageViewer.openImage(
      {
        url: fallbackUrl,
        caption: fallbackDec ? (fallbackDec.failed ? null : fallbackDec.text || null) : fallbackMessage.content,
        senderName: sender?.displayName || sender?.userName || '',
        createdAt: fallbackMessage.createdAt,
        messageId: fallbackMessage.id,
      },
      (targetId) => {
        void jumpToMessage(targetId)
      },
    )
  }

  return (
    <div className="flex h-full min-h-0 flex-1 flex-col overflow-hidden bg-[#F7F8FC] dark:bg-[#0B0F1A]">
      <header className="flex h-16 shrink-0 items-center gap-3 border-b border-slate-200/80 bg-white/85 px-4 backdrop-blur-md dark:border-slate-800 dark:bg-[#121826]/85">
        <Link
          to="/messages"
          className="rounded-xl p-1.5 hover:bg-slate-100 dark:hover:bg-slate-800 lg:hidden"
          aria-label={t('chat.back')}
        >
          <ArrowLeft className="h-5 w-5" />
        </Link>
        {!isGroup && peer ? (
          <Link
            to={`/users/${peer.userId}`}
            className="group -ml-1.5 flex min-w-0 flex-1 items-center gap-3 rounded-xl px-1.5 py-1 transition-colors hover:bg-slate-100/80 dark:hover:bg-slate-800/70"
          >
            <span className="relative shrink-0">
              <Avatar name={peerName} url={peer.avatarUrl} size="sm" />
              <PresenceDot
                online={peer.isOnline}
                label={presenceLabel}
                className="absolute -bottom-0.5 -right-0.5"
              />
            </span>
            <div className="min-w-0 flex-1">
              <div className="flex items-center gap-1.5">
                <p className="truncate text-sm font-semibold transition-colors group-hover:text-sky-600 dark:group-hover:text-sky-400">
                  {peerName}
                </p>
                <span
                  className="inline-flex shrink-0 items-center gap-0.5 rounded-full bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-semibold text-emerald-600 dark:text-emerald-400"
                  title={t('e2ee.badge_label')}
                >
                  <ShieldCheck className="h-3 w-3" />
                  <span className="hidden sm:inline">E2EE</span>
                </span>
              </div>
              <p className="truncate text-xs text-slate-500">
                {peerStatus ?? `@${peer.userName}`}
              </p>
            </div>
          </Link>
        ) : (
          <button
            type="button"
            onClick={() => isGroup && setGroupInfoOpen(true)}
            className="flex min-w-0 flex-1 items-center gap-3 rounded-xl px-1.5 py-1 text-left transition-colors hover:bg-slate-100/80 dark:hover:bg-slate-800/70"
          >
            {isGroup ? (
              conversation.avatarUrl ? (
                <Avatar name={peerName} url={conversation.avatarUrl} size="sm" />
              ) : (
                <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-sky-100 text-sky-700 dark:bg-sky-500/20 dark:text-sky-300">
                  <Users className="h-4 w-4" />
                </span>
              )
            ) : (
              <Avatar name={peerName} url={null} size="sm" />
            )}
            <div className="min-w-0 flex-1">
              <div className="flex items-center gap-1.5">
                <p className="truncate text-sm font-semibold">{peerName}</p>
                <span
                  className="inline-flex shrink-0 items-center gap-0.5 rounded-full bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-semibold text-emerald-600 dark:text-emerald-400"
                  title={t('e2ee.badge_label')}
                >
                  <ShieldCheck className="h-3 w-3" />
                  <span className="hidden sm:inline">E2EE</span>
                </span>
              </div>
              {isGroup && (
                <p className="truncate text-xs text-slate-500">
                  {`${t('chat.member_count', { count: conversation.members.length })} · ${t(
                    'chat.online_count',
                    { count: onlineMemberCount },
                  )}`}
                </p>
              )}
            </div>
          </button>
        )}

        {/* Giữ ngoài đúng 3 nút: Gọi thoại, Gọi video, Ghim tin nhắn — gom các tính năng khác vào menu ⋯ */}
        <div className="flex items-center gap-1">
          <Button
            variant="ghost"
            size="sm"
            onClick={() => startCall.mutate('Audio')}
            disabled={startCall.isPending || isConversationBlocked}
            title={t('call.start_audio')}
            aria-label={t('call.start_audio')}
          >
            <Phone className="h-4 w-4" />
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => startCall.mutate('Video')}
            disabled={startCall.isPending || isConversationBlocked}
            title={t('call.start_video')}
            aria-label={t('call.start_video')}
          >
            <Video className="h-4 w-4" />
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              setMediaOpen(false)
              setPinnedOpen((open) => !open)
            }}
            title={t('chat.pinned')}
            aria-label={t('chat.pinned')}
            aria-expanded={pinnedOpen}
            className="relative"
          >
            <Pin className="h-4 w-4" />
            {pinnedMessages.length > 0 && (
              <span className="absolute -right-1 -top-1 rounded-full bg-sky-600 px-1 text-[9px] font-semibold leading-4 text-white dark:bg-sky-500">
                {pinnedMessages.length}
              </span>
            )}
          </Button>

          <div ref={headerMenuRef} className="relative">
            <Button
              variant="ghost"
              size="sm"
              onClick={() => {
                setHeaderMenuOpen((open) => {
                  const next = !open
                  if (!next) setMuteOpen(false)
                  return next
                })
              }}
              title={t('chat.more_options')}
              aria-label={t('chat.more_options')}
              aria-expanded={headerMenuOpen}
              className={`relative ${
                headerMenuOpen || mediaOpen
                  ? 'bg-slate-100 text-slate-900 dark:bg-slate-800 dark:text-slate-100'
                  : ''
              }`}
            >
              <MoreHorizontal className="h-4 w-4" />
              {isMuted && (
                <span
                  className="absolute right-1 top-1 h-2 w-2 rounded-full bg-amber-500 ring-2 ring-white dark:ring-[#121826]"
                  title={t('chat.muted')}
                />
              )}
            </Button>

            {headerMenuOpen && (
              <div
                role="menu"
                aria-label={t('chat.more_options')}
                className="absolute right-0 top-full z-30 mt-2 w-72 overflow-hidden rounded-2xl border border-slate-200 bg-white p-1.5 text-sm text-slate-700 shadow-2xl dark:border-slate-700 dark:bg-[#121826] dark:text-slate-200"
              >
                <p className="px-2.5 py-1 text-[11px] font-semibold uppercase tracking-wider text-slate-400">
                  {t('chat.menu_section_content')}
                </p>

                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setPinnedOpen(false)
                    setMediaOpen((open) => !open)
                    setHeaderMenuOpen(false)
                  }}
                  className={`flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800 ${
                    mediaOpen ? 'bg-sky-50 text-sky-700 dark:bg-sky-500/15 dark:text-sky-300' : ''
                  }`}
                >
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-sky-500/15 text-sky-600 dark:text-sky-400">
                    <Images className="h-4 w-4" />
                  </span>
                  <span className="flex-1 truncate">{t('chat.shared_media')}</span>
                </button>

                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setHeaderMenuOpen(false)
                    setSearchOpen(true)
                  }}
                  className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800"
                >
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-indigo-500/15 text-indigo-600 dark:text-indigo-400">
                    <Search className="h-4 w-4" />
                  </span>
                  <span className="flex-1 truncate">{t('chat.search_in_conversation')}</span>
                </button>

                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setHeaderMenuOpen(false)
                    void openSummary()
                  }}
                  className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800"
                >
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-cyan-500/15 text-cyan-600 dark:text-cyan-400">
                    <Sparkles className="h-4 w-4" />
                  </span>
                  <span className="flex-1 truncate">{t('ai.summarize_btn')}</span>
                </button>

                <div className="my-1.5 border-t border-slate-200/80 dark:border-slate-700/80" />
                <p className="px-2.5 py-1 text-[11px] font-semibold uppercase tracking-wider text-slate-400">
                  {t('chat.menu_section_settings')}
                </p>

                {isGroup && (
                  <button
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setHeaderMenuOpen(false)
                      setGroupInfoOpen(true)
                    }}
                    className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800"
                  >
                    <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-violet-500/15 text-violet-600 dark:text-violet-400">
                      <Users className="h-4 w-4" />
                    </span>
                    <span className="flex-1 truncate">{t('chat.group_info')}</span>
                  </button>
                )}

                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setHeaderMenuOpen(false)
                    setSafetyModalOpen(true)
                  }}
                  className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800"
                >
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-emerald-500/15 text-emerald-600 dark:text-emerald-400">
                    <ShieldCheck className="h-4 w-4" />
                  </span>
                  <span className="flex-1 truncate">{t('e2ee.safety_title')}</span>
                  <span className="rounded-full bg-emerald-500/15 px-2 py-0.5 text-[10px] font-semibold text-emerald-600 dark:text-emerald-400">
                    {t('chat.e2ee_on_badge')}
                  </span>
                </button>

                <div>
                  <button
                    type="button"
                    role="menuitem"
                    aria-expanded={muteOpen}
                    onClick={() => setMuteOpen((open) => !open)}
                    className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-medium transition hover:bg-slate-100 dark:hover:bg-slate-800"
                  >
                    <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-amber-500/15 text-amber-600 dark:text-amber-400">
                      {isMuted ? <BellOff className="h-4 w-4" /> : <Bell className="h-4 w-4" />}
                    </span>
                    <span className="flex-1 truncate">{t('chat.notifications_label')}</span>
                    <span className="text-[11px] text-slate-400">
                      {isMuted ? t('chat.notifications_muted') : t('chat.notifications_on')}
                    </span>
                    <ChevronDown
                      className={`h-3.5 w-3.5 text-slate-400 transition-transform ${
                        muteOpen ? 'rotate-180' : ''
                      }`}
                    />
                  </button>

                  {muteOpen && (
                    <div className="mb-1 ml-9 mr-1 mt-1 grid grid-cols-2 gap-1 rounded-xl border border-slate-200 bg-slate-50 p-1.5 dark:border-slate-700 dark:bg-[#0B0F1A]">
                      {MUTE_OPTIONS.map((option) => (
                        <button
                          key={option.duration}
                          type="button"
                          onClick={() => muteMutation.mutate(option.duration)}
                          disabled={muteMutation.isPending}
                          className={`rounded-lg px-2 py-1 text-left text-[11px] transition hover:bg-white dark:hover:bg-slate-800 ${
                            option.duration === 'Forever' ? 'col-span-2' : ''
                          }`}
                        >
                          {t(option.label)}
                        </button>
                      ))}
                    </div>
                  )}
                </div>

                {!isGroup && peer && !isConversationBlocked && (
                  <>
                    <div className="my-1.5 border-t border-slate-200/80 dark:border-slate-700/80" />
                    <button
                      type="button"
                      role="menuitem"
                      onClick={() => {
                        setHeaderMenuOpen(false)
                        setConfirmingBlock(true)
                      }}
                      className="flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-left text-xs font-semibold text-rose-600 transition hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-950/50"
                    >
                      <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-rose-500/15">
                        <Ban className="h-4 w-4" />
                      </span>
                      <span className="flex-1 truncate">{t('social.block_user_full')}</span>
                    </button>
                  </>
                )}
              </div>
            )}
          </div>
        </div>
      </header>

      {pinnedOpen && (
        <PinnedPanel
          pinned={pinnedMessages}
          loading={pinnedQuery.isLoading}
          error={pinnedQuery.isError}
          onClose={() => setPinnedOpen(false)}
          onJump={(messageId) => void jumpToMessage(messageId)}
          onUnpin={(messageId) => pinMutation.mutate({ messageId, pinned: true })}
        />
      )}

      {mediaOpen && conversationId && (
        <ConversationMediaPanel
          conversationId={conversationId}
          onClose={() => setMediaOpen(false)}
          onJumpToMessage={(messageId) => void jumpToMessage(messageId)}
        />
      )}

      <div
        ref={scrollContainerRef}
        onScroll={handleScrollContainer}
        className="min-h-0 flex-1 overflow-y-auto px-4 py-3"
      >
        {messagesQuery.isLoading ? (
          <div className="flex items-center justify-center gap-2 py-8 text-sm text-slate-500">
            <Spinner /> {t('social.loading')}
          </div>
        ) : messagesQuery.isError ? (
          <Alert variant="error">{t('chat.error')}</Alert>
        ) : visibleMessages.length === 0 ? (
          <p className="py-8 text-center text-sm text-slate-500">{t('chat.no_messages')}</p>
        ) : (
          <>
            {context ? (
              <div className="mb-2 flex items-center justify-between gap-2 rounded-lg bg-amber-50 px-2 py-1 text-xs text-amber-700 dark:bg-amber-950 dark:text-amber-200">
                <span>{t('chat.context_banner')}</span>
                <button
                  type="button"
                  onClick={() => {
                    initialScrolledRef.current = false
                    setContext(null)
                    setSearchTerm('')
                    if (searchParams.get('focus') && conversationId) {
                      navigate(`/messages/${conversationId}`, { replace: true })
                    }
                  }}
                  className="shrink-0 font-semibold underline"
                >
                  {t('chat.context_latest')}
                </button>
              </div>
            ) : (
              messagesQuery.hasNextPage && (
                <div className="mb-3 text-center">
                  <button
                    type="button"
                    className="text-xs font-semibold text-sky-600 hover:underline disabled:opacity-60 dark:text-sky-400"
                    onClick={() => void messagesQuery.fetchNextPage()}
                    disabled={messagesQuery.isFetchingNextPage}
                  >
                    {messagesQuery.isFetchingNextPage ? t('social.loading') : t('chat.load_older')}
                  </button>
                </div>
              )
            )}

            <ul ref={messageListRef} className="space-y-1.5">
              {visibleMessages.map((message, index) => {
                const mine = message.senderId === me?.id
                const sender = conversation.members.find(
                  (member) => member.userId === message.senderId,
                )
                const isSystemOrCall = message.type === 'System' || message.type === 'Call'
                const prev = index > 0 ? visibleMessages[index - 1] : null
                const prevIsSystemOrCall = prev
                  ? prev.type === 'System' || prev.type === 'Call'
                  : false
                const withinClusterWindow =
                  prev !== null &&
                  Date.parse(message.createdAt) - Date.parse(prev.createdAt) <= 5 * 60 * 1000
                const isFirstInGroup =
                  !prev ||
                  prev.senderId !== message.senderId ||
                  isSystemOrCall ||
                  prevIsSystemOrCall ||
                  !withinClusterWindow
                const isLastOwn = mine && message.id === lastOwnMessage?.id

                return (
                  <MessageBubble
                    key={message.id}
                    message={message}
                    isMine={mine}
                    isPinned={pinnedIds.has(message.id)}
                    senderId={sender?.userId}
                    senderName={sender?.displayName || sender?.userName}
                    senderAvatarUrl={sender?.avatarUrl ?? null}
                    showSender={!mine && isFirstInGroup && !isSystemOrCall}
                    showAvatar={!mine && !isSystemOrCall && isFirstInGroup}
                    reserveAvatarSpace={!mine && !isSystemOrCall}
                    isGroupStartSpacing={isFirstInGroup && index > 0}
                    readStatus={isLastOwn ? lastOwnStatus ?? undefined : undefined}
                    readStatusTitle={isLastOwn ? lastOwnStatusTitle : undefined}
                    highlighted={highlightedId === message.id}
                    highlightTerm={searchTerm || undefined}
                    language={i18n.language}
                    onReply={startReply}
                    onEdit={startEdit}
                    onRecall={confirmRecall}
                    onReact={(target, reaction) => reactionMutation.mutate({ message: target, reaction })}
                    onJumpTo={(messageId) => void jumpToMessage(messageId)}
                    onPin={(target) => pinMutation.mutate({ messageId: target.id, pinned: false })}
                    onUnpin={(target) => pinMutation.mutate({ messageId: target.id, pinned: true })}
                    onForward={setForwarding}
                    onOpenImage={(mediaId, url) => void openChatImage(mediaId, url, message)}
                  />
                )
              })}
            </ul>
          </>
        )}
        <div ref={bottomRef} />
      </div>

      <footer className="shrink-0 border-t border-slate-200/80 bg-white px-4 py-3 dark:border-slate-800 dark:bg-[#121826]">
        {isConversationBlocked ? (
          isBlockedByMe && peer ? (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 bg-slate-50 px-4 py-2.5 text-xs dark:border-slate-800 dark:bg-[#1A2234]">
              <span className="text-slate-600 dark:text-slate-300">
                {t('chat.blocked_by_me_banner', { name: peerName })}
              </span>
              <Button
                variant="outline"
                size="sm"
                onClick={() => unblockPeerMutation.mutate(peer.userId)}
                disabled={unblockPeerMutation.isPending}
              >
                {t('social.unblock_user')}
              </Button>
            </div>
          ) : (
            <div className="rounded-xl border border-slate-200 bg-slate-50 px-4 py-2.5 text-center text-xs text-slate-500 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-400">
              {t('chat.blocked_by_peer_banner')}
            </div>
          )
        ) : (
          <>
            {(replyTo || activeEditing) && (
          <div className="mb-2 flex items-start gap-2 rounded-xl border-l-2 border-sky-500 bg-slate-50 px-3 py-1.5 dark:bg-[#1A2234]">
            <div className="min-w-0 flex-1">
              <p className="flex items-center gap-1 text-xs font-semibold text-sky-700 dark:text-sky-300">
                {activeEditing ? <Pencil className="h-3 w-3" /> : <Reply className="h-3 w-3" />}
                {activeEditing
                  ? t('chat.editing')
                  : `${t('chat.reply_to')} ${
                      conversation.members.find((member) => member.userId === replyTo?.senderId)
                        ?.displayName ?? ''
                    }`}
              </p>
              <p className="line-clamp-1 text-xs text-slate-500 dark:text-slate-400">
                <ComposerPreviewText target={(activeEditing ?? replyTo)!} />
              </p>
            </div>
            <button
              type="button"
              onClick={cancelComposerAction}
              className="rounded-full p-1 text-slate-500 hover:bg-slate-200 dark:hover:bg-slate-800"
              aria-label={t('chat.cancel')}
            >
              <X className="h-3 w-3" />
            </button>
          </div>
        )}

        {/*
          "Đang nhập" ngay trên khung nhập (theo yêu cầu 2026-11-17). Giữ chiều cao cố định
          để ô nhập không bị giật lên/xuống khi có/không có người gõ.
        */}
        <p
          className="h-5 truncate px-1 text-xs text-slate-500 dark:text-slate-400"
          aria-live="polite"
        >
          {typingText}
        </p>

        {pendingAttachment && !activeEditing && (
          <div className="mb-2 flex items-center gap-2.5">
            {pendingAttachment.resourceType === 'Image' ? (
              <img src={pendingAttachment.url} alt="" className="h-14 w-14 rounded-lg object-cover" />
            ) : pendingAttachment.resourceType === 'Video' ? (
              <div className="flex items-center gap-2 rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 dark:border-slate-700 dark:bg-[#1A2234]">
                <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-900 text-white">
                  <Play className="ml-0.5 h-4 w-4 fill-current" />
                </span>
                <div className="min-w-0 max-w-[220px]">
                  <p className="truncate text-xs font-semibold text-slate-800 dark:text-slate-100">
                    {pendingAttachment.originalFilename || t('media.video')}
                  </p>
                  <p className="text-[11px] text-slate-400">
                    {formatFileSize(pendingAttachment.sizeBytes)}
                  </p>
                </div>
              </div>
            ) : (
              (() => {
                const badge = getFileBadge(pendingAttachment.originalFilename, pendingAttachment.mimeType)
                return (
                  <div className="flex items-center gap-2 rounded-xl border border-slate-200 bg-slate-50 px-3 py-1.5 dark:border-slate-700 dark:bg-[#1A2234]">
                    <span
                      className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-lg text-[10px] font-extrabold ${badge.badgeClass}`}
                    >
                      {badge.label}
                    </span>
                    <div className="min-w-0 max-w-[220px]">
                      <p className="truncate text-xs font-semibold text-slate-800 dark:text-slate-100">
                        {pendingAttachment.originalFilename || t('media.document')}
                      </p>
                      <p className="text-[11px] text-slate-400">
                        {formatFileSize(pendingAttachment.sizeBytes)}
                      </p>
                    </div>
                  </div>
                )
              })()
            )}
            <button
              type="button"
              onClick={() => setPendingAttachment(null)}
              className="rounded-full bg-slate-200 p-1 text-slate-700 hover:bg-rose-500 hover:text-white dark:bg-slate-700 dark:text-slate-200"
              aria-label={t('chat.remove_image')}
            >
              <X className="h-3 w-3" />
            </button>
          </div>
        )}

        <div className="flex items-center gap-1.5">
          <input
            ref={imageInputRef}
            type="file"
            accept={ACCEPT_IMAGE}
            hidden
            onChange={(event) => void handleAttachment(event.target.files, 'Image')}
          />
          <input
            ref={videoInputRef}
            type="file"
            accept={ACCEPT_VIDEO}
            hidden
            onChange={(event) => void handleAttachment(event.target.files, 'Video')}
          />
          <input
            ref={documentInputRef}
            type="file"
            accept={ACCEPT_FILE}
            hidden
            onChange={(event) => void handleAttachment(event.target.files, 'File')}
          />

          {/* Ba nút icon riêng biệt trong khung chat: Ảnh (≤ 5 MB), Video (≤ 250 MB), Tài liệu (≤ 100 MB) */}
          <Button
            variant="ghost"
            size="sm"
            onClick={() => imageInputRef.current?.click()}
            disabled={uploading || activeEditing !== null}
            title={t('chat.add_image')}
            aria-label={t('chat.add_image')}
            className="px-2"
          >
            {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <ImagePlus className="h-4 w-4" />}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => videoInputRef.current?.click()}
            disabled={uploading || activeEditing !== null}
            title={t('chat.add_video')}
            aria-label={t('chat.add_video')}
            className="px-2"
          >
            {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Film className="h-4 w-4" />}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => documentInputRef.current?.click()}
            disabled={uploading || activeEditing !== null}
            title={t('chat.add_file')}
            aria-label={t('chat.add_file')}
            className="px-2"
          >
            {uploading ? <Loader2 className="h-4 w-4 animate-spin" /> : <FileText className="h-4 w-4" />}
          </Button>

          <input
            ref={draftInputRef}
            value={draft}
            onChange={(event) => {
              setDraft(event.target.value)
              if (event.target.value.trim().length > 0 && !activeEditing) {
                notifyTyping()
              } else {
                // Xoá hết nội dung (hoặc đang sửa) → không còn "đang nhập".
                stopTyping()
              }
            }}
            onKeyDown={(event) => {
              if (event.key === 'Enter' && !event.shiftKey) {
                event.preventDefault()
                submit()
              }
            }}
            placeholder={activeEditing ? t('chat.edit_placeholder') : t('chat.placeholder')}
            maxLength={4000}
            className="h-10 min-w-0 flex-1 rounded-xl border border-slate-200 bg-slate-50 px-3.5 text-sm outline-none focus:border-sky-500 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100 dark:focus:bg-[#0B0F1A]"
          />

          <Button
            size="sm"
            onClick={submit}
            disabled={
              editMutation.isPending ||
              uploading ||
              (draft.trim().length === 0 && !pendingAttachment)
            }
          >
            {editMutation.isPending ? (
              <Loader2 className="h-4 w-4 animate-spin" />
            ) : (
              <Send className="h-4 w-4" />
            )}
            {activeEditing ? t('chat.save') : t('chat.send')}
          </Button>
        </div>
          </>
        )}
      </footer>

      {searchOpen && (
        <MessageSearchPanel
          conversationId={conversationId!}
          onClose={() => setSearchOpen(false)}
          onPick={pickSearchResult}
        />
      )}

      {forwarding && (
        <ForwardDialog
          sourceConversationId={conversationId!}
          message={forwarding}
          onClose={() => setForwarding(null)}
          onForwarded={(forwarded) => {
            if (forwarded.conversationId === conversationId) {
              appendMessageToCache(queryClient, forwarded)
            }
            queryClient.invalidateQueries({ queryKey: ['conversations'] })
          }}
        />
      )}

      {isGroup && groupInfoOpen && me && (
        <GroupInfoModal
          conversation={conversation}
          currentUserId={me.id}
          onClose={() => setGroupInfoOpen(false)}
          onLeftGroup={() => navigate('/messages')}
        />
      )}

      {!isGroup && peer && confirmingBlock && (
        <BlockUserConfirmModal
          displayName={peerName}
          isBlocking={blockPeerMutation.isPending}
          onCancel={() => setConfirmingBlock(false)}
          onConfirm={() => blockPeerMutation.mutate(peer.userId)}
        />
      )}

      {summaryModalOpen && (
        <div
          role="dialog"
          aria-modal="true"
          className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4 backdrop-blur-xs"
        >
          <div className="w-full max-w-lg space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
                  <Sparkles className="h-4 w-4" />
                </span>
                <div>
                  <h3 className="text-base font-bold text-slate-900 dark:text-slate-100">
                    {t('ai.summarize_title')}
                  </h3>
                  {summaryData && (
                    <p className="text-xs text-slate-500 dark:text-slate-400">
                      {t('ai.summarize_count', { count: summaryData.summarizedMessageCount })}
                    </p>
                  )}
                </div>
              </div>
              <button
                type="button"
                onClick={() => setSummaryModalOpen(false)}
                className="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800"
                aria-label={t('common.close')}
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            {summarizing ? (
              <div className="flex items-center justify-center gap-2 py-8 text-xs text-slate-500">
                <Spinner /> {t('ai.summarize_loading')}
              </div>
            ) : summaryErrorCode === 'E2EE_SUMMARY_DISABLED' ? (
              <Alert variant="error">{t('e2ee.ai_summarize_disabled')}</Alert>
            ) : summaryErrorCode ? (
              <Alert variant="error">{translateErrorCode(t, summaryErrorCode)}</Alert>
            ) : summaryData?.summary ? (
              <div className="max-h-80 overflow-y-auto rounded-xl bg-slate-50 p-3.5 text-slate-700 dark:bg-[#1A2234] dark:text-slate-200">
                <AiMarkdownContent content={summaryData.summary} />
              </div>
            ) : (
              <p className="py-6 text-center text-xs text-slate-500">{t('ai.summarize_empty')}</p>
            )}

            <div className="flex justify-end">
              <Button variant="outline" size="sm" onClick={() => setSummaryModalOpen(false)}>
                {t('common.close')}
              </Button>
            </div>
          </div>
        </div>
      )}

      {safetyModalOpen && conversationId && (
        <E2eeSafetyModal
          conversationId={conversationId}
          onClose={() => setSafetyModalOpen(false)}
        />
      )}

      {me && (e2eeStatus === 'needs_setup' || e2eeStatus === 'needs_unlock') && (
        <E2eePinModal
          userId={me.id}
          mode={e2eeStatus === 'needs_setup' ? 'setup' : 'unlock'}
        />
      )}
    </div>
  )
}

function ComposerPreviewText({ target }: { target: ChatMessage }) {
  const { t } = useTranslation()
  const decrypted = useDecryptedMessage(
    target.conversationId,
    target.content,
    Boolean(target.isEncrypted),
  )

  const attachmentFallback =
    target.type === 'Video'
      ? t('chat.video_preview')
      : target.type === 'File'
        ? t('chat.file_preview')
        : t('chat.image_preview')

  if (decrypted.encrypted) {
    if (decrypted.decrypting || decrypted.failed) {
      return <>{t('e2ee.encrypted_preview')}</>
    }
    return <>{decrypted.text || attachmentFallback}</>
  }

  return <>{target.content || attachmentFallback}</>
}
