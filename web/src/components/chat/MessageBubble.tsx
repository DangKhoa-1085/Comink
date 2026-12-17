import { useEffect, useRef, useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import {
  Check,
  Copy,
  CornerUpRight,
  Disc,
  Download,
  Eye,
  FileText,
  Loader2,
  Lock,
  MoreHorizontal,
  Pencil,
  Phone,
  Pin,
  PinOff,
  Play,
  Reply,
  RotateCcw,
  SmilePlus,
  Video,
} from 'lucide-react'
import { callsApi, type CallRecordingDto } from '../../api/calls'
import type { ChatMessage, MessageAttachment } from '../../api/conversations'
import { useDecryptedMediaUrl, useDecryptedMessage } from '../../hooks/useE2eeDecryption'
import type { EncryptedAttachmentMeta } from '../../lib/e2eeCrypto'
import { Avatar } from '../social/Avatar'
import { formatCallMessage } from '../../lib/callFormat'
import { timeAgo } from '../../lib/format'
import { splitHighlight } from '../../lib/highlight'
import {
  formatDuration,
  formatFileSize,
  getFileBadge,
  triggerFileDownload,
} from '../../lib/mediaValidation'
import { REACTIONS } from '../../lib/reactions'
import { imageViewer } from '../../stores/imageViewerStore'
import { mediaPreview } from '../../stores/mediaPreviewStore'
import { ImageZoomBadge } from '../ui/ImageLightbox'

/** Cửa sổ sửa/thu hồi — phải khớp `MessageActionRules.ActionWindowHours` ở backend. */
const ACTION_WINDOW_MS = 24 * 60 * 60 * 1000

interface MessageBubbleProps {
  message: ChatMessage
  isMine: boolean
  /** Tin đang được ghim trong hội thoại (NC Ưu tiên 2). */
  isPinned: boolean
  senderId?: string
  /** Tên người gửi — hiện ở đầu cụm trong nhóm và dùng làm fallback cho Avatar. */
  senderName?: string
  senderAvatarUrl?: string | null
  showSender: boolean
  showAvatar?: boolean
  reserveAvatarSpace?: boolean
  isGroupStartSpacing?: boolean
  /** "Đã gửi"/"Đã đọc"/"Đã xem bởi …" — chỉ truyền cho tin cuối của chính mình. */
  readStatus?: string
  readStatusTitle?: string
  highlighted: boolean
  /** Từ khoá tìm kiếm cần tô sáng trong nội dung tin (NC Ưu tiên 2). */
  highlightTerm?: string
  language: string
  onReply: (message: ChatMessage) => void
  onEdit: (message: ChatMessage) => void
  onRecall: (message: ChatMessage) => void
  onReact: (message: ChatMessage, reaction: string) => void
  onJumpTo: (messageId: string) => void
  onPin: (message: ChatMessage) => void
  onUnpin: (message: ChatMessage) => void
  onForward: (message: ChatMessage) => void
  onOpenImage?: (mediaId: string, url: string) => void
}

/**
 * Một bong bóng tin nhắn kèm thao tác (NC Ưu tiên 2): trích dẫn phản hồi, nhãn chuyển tiếp,
 * cảm xúc, menu phản hồi/sao chép/sửa/thu hồi, trạng thái "đã chỉnh sửa"/"đã thu hồi".
 */
export function MessageBubble({
  message,
  isMine,
  isPinned,
  senderId,
  senderName,
  senderAvatarUrl,
  showSender,
  showAvatar = false,
  reserveAvatarSpace = false,
  isGroupStartSpacing = false,
  readStatus,
  readStatusTitle,
  highlighted,
  highlightTerm,
  language,
  onReply,
  onEdit,
  onRecall,
  onReact,
  onJumpTo,
  onPin,
  onUnpin,
  onForward,
  onOpenImage,
}: MessageBubbleProps) {
  const { t } = useTranslation()
  const [menuOpen, setMenuOpen] = useState(false)
  const [pickerOpen, setPickerOpen] = useState(false)
  const [copied, setCopied] = useState(false)
  // Thời điểm render lần đầu — không gọi Date.now() trực tiếp trong render (quy tắc purity).
  const [mountedAt] = useState(() => Date.now())
  const rootRef = useRef<HTMLLIElement | null>(null)

  const isOptimistic = message.id.startsWith('optimistic-')
  const isDeleted = message.deletedAt !== null
  const withinWindow = mountedAt - Date.parse(message.createdAt) <= ACTION_WINDOW_MS
  const isUserContent = message.type !== 'System' && message.type !== 'Call'
  const canModify = !isOptimistic && isMine && !isDeleted && withinWindow && isUserContent
  // Tin cuộc gọi là bản ghi hệ thống, không phản hồi/ghim/thả cảm xúc được.
  const canInteract = !isOptimistic && !isDeleted && message.type !== 'System' && message.type !== 'Call'
  const decrypted = useDecryptedMessage(message.conversationId, message.content, message.isEncrypted)
  const decryptedReply = useDecryptedMessage(
    message.conversationId,
    message.replyTo?.contentPreview,
    message.replyTo?.isEncrypted,
  )
  const displayText = decrypted.encrypted ? decrypted.text : (message.content ?? '')
  const canCopy = !isDeleted && !decrypted.failed && displayText.length > 0
  const replyTo = message.replyTo

  // Đóng menu khi bấm ra ngoài hoặc nhấn Esc.
  useEffect(() => {
    if (!menuOpen) {
      return
    }

    const onPointerDown = (event: MouseEvent | TouchEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) {
        setMenuOpen(false)
        setPickerOpen(false)
      }
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMenuOpen(false)
        setPickerOpen(false)
      }
    }

    document.addEventListener('mousedown', onPointerDown)
    document.addEventListener('touchstart', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('mousedown', onPointerDown)
      document.removeEventListener('touchstart', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [menuOpen])

  const closeMenu = () => {
    setMenuOpen(false)
    setPickerOpen(false)
  }

  const copyContent = async () => {
    if (!displayText) {
      return
    }

    try {
      await navigator.clipboard.writeText(displayText)
      setCopied(true)
      setTimeout(() => setCopied(false), 1500)
    } catch {
      // Trình duyệt chặn clipboard (không phải HTTPS): bỏ qua, người dùng vẫn chọn được văn bản.
    }
    closeMenu()
  }

  const bubbleTone = isMine
    ? 'rounded-2xl rounded-br-sm bg-sky-600 px-3.5 py-2.5 text-sm text-white shadow-xs dark:bg-sky-500'
    : 'rounded-2xl rounded-bl-sm border border-slate-200/80 bg-white px-3.5 py-2.5 text-sm text-slate-800 shadow-xs dark:border-slate-800 dark:bg-[#1E293B] dark:text-slate-100'

  const avatarNode = showAvatar ? (
    senderId ? (
      <Link
        to={`/users/${senderId}`}
        title={senderName}
        className="transition-opacity hover:opacity-85"
      >
        <Avatar name={senderName || '?'} url={senderAvatarUrl ?? null} size="sm" />
      </Link>
    ) : (
      <Avatar name={senderName || '?'} url={senderAvatarUrl ?? null} size="sm" />
    )
  ) : null

  return (
    <li
      ref={rootRef}
      id={`message-${message.id}`}
      className={`${
        isMine
          ? 'flex justify-end'
          : reserveAvatarSpace
            ? 'flex items-start justify-start gap-2'
            : 'flex justify-start'
      } ${isGroupStartSpacing ? 'pt-2' : ''}`}
    >
      {!isMine && reserveAvatarSpace && (
        <div className="flex w-8 shrink-0 justify-center pt-0.5">{avatarNode}</div>
      )}
      <div className={isMine ? 'flex max-w-[75%] flex-col items-end' : 'flex max-w-[75%] flex-col items-start'}>
        {!isMine && showSender && senderName && (
          <span className="mb-0.5 text-[11px] font-medium text-slate-500 dark:text-slate-400">
            {senderName}
          </span>
        )}

        <div className={isMine ? 'flex flex-row-reverse items-end gap-1' : 'flex items-end gap-1'}>
          <div
            className={`${bubbleTone} transition-all ${
              highlighted ? 'ring-2 ring-amber-400 ring-offset-2 dark:ring-offset-slate-900' : ''
            } ${isOptimistic ? 'opacity-80' : ''}`}
          >
            {replyTo && (
              <button
                type="button"
                onClick={() => {
                  if (!replyTo.isDeleted) {
                    onJumpTo(replyTo.messageId)
                  }
                }}
                disabled={replyTo.isDeleted}
                className={
                  isMine
                    ? 'mb-1.5 block w-full rounded-lg border-l-2 border-white/70 bg-white/15 px-2.5 py-1 text-left text-xs text-white/95 disabled:cursor-default'
                    : 'mb-1.5 block w-full rounded-lg border-l-2 border-sky-500 bg-slate-50 px-2.5 py-1 text-left text-xs text-slate-600 dark:bg-[#121826] dark:text-slate-300'
                }
              >
                <span className="block truncate font-semibold">{replyTo.senderDisplayName}</span>
                <span className="line-clamp-2">
                  {replyTo.isDeleted
                    ? t('chat.recalled')
                    : (decryptedReply.encrypted
                        ? decryptedReply.failed
                          ? t('e2ee.encrypted_preview')
                          : decryptedReply.text
                        : replyTo.contentPreview) ||
                      (replyTo.type === 'Video'
                        ? t('chat.video_preview')
                        : replyTo.type === 'File'
                          ? t('chat.file_preview')
                          : t('chat.image_preview'))}
                </span>
              </button>
            )}

            {message.forwardedFrom && (
              <p
                className={`mb-1 flex items-center gap-1 text-xs italic ${
                  isMine ? 'text-sky-100' : 'text-slate-500 dark:text-slate-400'
                }`}
              >
                <CornerUpRight className="h-3 w-3 shrink-0" />
                {t('chat.forwarded_from', { name: message.forwardedFrom.senderDisplayName })}
              </p>
            )}

            {isDeleted ? (
              <p className={`italic ${isMine ? 'text-sky-100' : 'text-slate-400'}`}>
                {t('chat.recalled')}
              </p>
            ) : (
              <>
                {message.attachments.length > 0 && (
                  <div className="mb-1 space-y-1.5">
                    {message.attachments.map((attachment) => (
                      <MessageAttachmentItem
                        key={attachment.mediaId}
                        attachment={attachment}
                        decryptedMeta={decrypted.attachments.find((a) => a.mediaId === attachment.mediaId)}
                        isMine={isMine}
                        senderName={senderName}
                        messageCreatedAt={message.createdAt}
                        messageId={message.id}
                        caption={displayText || null}
                        onOpenImage={onOpenImage}
                      />
                    ))}
                  </div>
                )}
                {message.type === 'Call' ? (
                  <div className="space-y-1.5">
                    <p className="flex items-center gap-1.5 whitespace-pre-wrap break-words">
                      {message.content?.startsWith('call:Video:') ? (
                        <Video className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                      ) : (
                        <Phone className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                      )}
                      <span>{formatCallMessage(message.content, t)}</span>
                    </p>
                    {message.callId && message.content?.endsWith(':Completed') && (
                      <CallRecordingsPanel callId={message.callId} isMine={isMine} />
                    )}
                  </div>
                ) : decrypted.encrypted && decrypted.decrypting ? (
                  <p className="flex items-center gap-1.5 text-xs italic opacity-75">
                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                    {t('e2ee.decrypting')}
                  </p>
                ) : decrypted.encrypted && decrypted.failed ? (
                  <p className="flex items-center gap-1.5 text-xs italic opacity-80">
                    <Lock className="h-3.5 w-3.5 shrink-0" />
                    {t('e2ee.cannot_decrypt')}
                  </p>
                ) : (
                  displayText && (
                    <p className="whitespace-pre-wrap break-words">
                      {splitHighlight(displayText, highlightTerm).map((segment, index) =>
                        segment.match ? (
                          <mark
                            key={index}
                            className="rounded-sm bg-amber-300 px-0.5 font-medium text-slate-900"
                          >
                            {segment.text}
                          </mark>
                        ) : (
                          <span key={index}>{segment.text}</span>
                        ),
                      )}
                    </p>
                  )
                )}
              </>
            )}

            <span
              className={
                isMine ? 'mt-1 block text-[11px] text-sky-100/90' : 'mt-1 block text-[11px] text-slate-400'
              }
            >
              {timeAgo(message.createdAt, language)}
              {message.editedAt && !isDeleted ? ` · ${t('chat.edited')}` : ''}
            </span>
          </div>

          <div className="relative">
            {canInteract && (
              <button
                type="button"
                onClick={() => {
                  setMenuOpen((open) => !open)
                  setPickerOpen(false)
                }}
                aria-label={t('chat.message_actions')}
                aria-haspopup="menu"
                aria-expanded={menuOpen}
                className="rounded-full p-1 text-slate-400 opacity-60 transition hover:bg-slate-100 hover:text-slate-600 focus:opacity-100 dark:hover:bg-slate-800 dark:hover:text-slate-200"
              >
                <MoreHorizontal className="h-4 w-4" />
              </button>
            )}

            {menuOpen && canInteract && (
              <div
                role="menu"
                className={`absolute bottom-full z-30 mb-1 overflow-hidden rounded-xl border border-slate-200 bg-white p-1 text-sm text-slate-700 shadow-lg dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 ${
                  pickerOpen ? 'w-max' : 'w-48'
                } ${isMine ? 'right-0' : 'left-0'}`}
              >
                {pickerOpen ? (
                  <div className="flex items-center gap-1 px-1 py-1">
                    {REACTIONS.map((reaction) => (
                      <button
                        key={reaction.key}
                        type="button"
                        onClick={() => {
                          onReact(message, reaction.key)
                          closeMenu()
                        }}
                        aria-label={t(`chat.reaction_${reaction.key}`)}
                        className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full text-lg transition hover:scale-110 hover:bg-slate-100 dark:hover:bg-slate-800"
                      >
                        {reaction.emoji}
                      </button>
                    ))}
                  </div>
                ) : (
                  <>
                    <MenuItem
                      icon={<Reply className="h-4 w-4" />}
                      label={t('chat.reply')}
                      onClick={() => {
                        onReply(message)
                        closeMenu()
                      }}
                    />
                    <MenuItem
                      icon={<SmilePlus className="h-4 w-4" />}
                      label={t('chat.react')}
                      onClick={() => setPickerOpen(true)}
                    />
                    <MenuItem
                      icon={<CornerUpRight className="h-4 w-4" />}
                      label={t('chat.forward')}
                      onClick={() => {
                        onForward(message)
                        closeMenu()
                      }}
                    />
                    <MenuItem
                      icon={isPinned ? <PinOff className="h-4 w-4" /> : <Pin className="h-4 w-4" />}
                      label={isPinned ? t('chat.unpin') : t('chat.pin')}
                      onClick={() => {
                        if (isPinned) {
                          onUnpin(message)
                        } else {
                          onPin(message)
                        }
                        closeMenu()
                      }}
                    />
                    {canCopy && (
                      <MenuItem
                        icon={copied ? <Check className="h-4 w-4" /> : <Copy className="h-4 w-4" />}
                        label={copied ? t('chat.copied') : t('chat.copy')}
                        onClick={() => void copyContent()}
                      />
                    )}
                    {canModify && (
                      <MenuItem
                        icon={<Pencil className="h-4 w-4" />}
                        label={t('chat.edit')}
                        onClick={() => {
                          onEdit(message)
                          closeMenu()
                        }}
                      />
                    )}
                    {canModify && (
                      <MenuItem
                        icon={<RotateCcw className="h-4 w-4" />}
                        label={t('chat.recall')}
                        onClick={() => {
                          onRecall(message)
                          closeMenu()
                        }}
                        danger
                      />
                    )}
                  </>
                )}
              </div>
            )}
          </div>
        </div>

        {!isDeleted && message.reactions.length > 0 && (
          <div className="mt-1 flex flex-wrap gap-1">
            {message.reactions.map((reaction) => (
              <button
                key={reaction.reaction}
                type="button"
                onClick={() => onReact(message, reaction.reaction)}
                aria-pressed={reaction.reactedByMe}
                className={
                  reaction.reactedByMe
                    ? 'flex items-center gap-0.5 rounded-full border border-sky-300 bg-sky-50 px-2 py-0.5 text-xs text-sky-700 dark:border-sky-500/40 dark:bg-sky-500/20 dark:text-sky-200'
                    : 'flex items-center gap-0.5 rounded-full border border-slate-200 bg-white px-2 py-0.5 text-xs text-slate-600 hover:border-slate-300 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-300'
                }
              >
                <span>{reaction.emoji}</span>
                <span>{reaction.count}</span>
              </button>
            ))}
          </div>
        )}

        {readStatus && (
          <span
            className="mt-0.5 block max-w-full truncate text-[10px] text-slate-400"
            title={readStatusTitle}
          >
            {readStatus}
          </span>
        )}
      </div>
    </li>
  )
}

interface MenuItemProps {
  icon: ReactNode
  label: string
  onClick: () => void
  danger?: boolean
}

function MenuItem({ icon, label, onClick, danger = false }: MenuItemProps) {
  return (
    <button
      type="button"
      role="menuitem"
      onClick={onClick}
      className={`flex w-full items-center gap-2 rounded-lg px-2 py-1.5 text-left text-sm transition ${
        danger
          ? 'text-rose-600 hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-950'
          : 'hover:bg-slate-100 dark:hover:bg-slate-800'
      }`}
    >
      {icon}
      {label}
    </button>
  )
}

interface MessageAttachmentItemProps {
  attachment: MessageAttachment
  decryptedMeta: EncryptedAttachmentMeta | undefined
  isMine: boolean
  senderName?: string
  messageCreatedAt: string
  messageId: string
  caption: string | null
  onOpenImage?: (mediaId: string, url: string) => void
}

function MessageAttachmentItem({
  attachment,
  decryptedMeta,
  isMine,
  senderName,
  messageCreatedAt,
  messageId,
  caption,
  onOpenImage,
}: MessageAttachmentItemProps) {
  const { t } = useTranslation()
  const isEncrypted = Boolean(attachment.isEncrypted)
  const { url: resolvedUrl, loading, error } = useDecryptedMediaUrl(
    attachment.mediaId,
    attachment.url,
    isEncrypted,
    decryptedMeta,
  )

  const displayFilename =
    decryptedMeta?.name ?? attachment.originalFilename ?? t('chat.file_preview')
  const displayMimeType = decryptedMeta?.mimeType ?? attachment.mimeType ?? ''
  const displaySizeBytes = decryptedMeta?.size ?? attachment.sizeBytes
  const displayDuration = attachment.durationSeconds

  if (isEncrypted && !resolvedUrl) {
    return (
      <div
        data-message-attachment={messageId}
        className={`flex items-center gap-2 rounded-xl border px-3 py-2 text-xs ${
          isMine
            ? 'border-white/25 bg-white/10 text-white'
            : 'border-slate-200 bg-slate-50 text-slate-600 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-300'
        }`}
      >
        {loading ? (
          <>
            <Loader2 className="h-4 w-4 shrink-0 animate-spin" />
            <span>{t('e2ee.decrypting_media')}</span>
          </>
        ) : (
          <>
            <Lock className="h-4 w-4 shrink-0" />
            <span>{error ? t('e2ee.cannot_decrypt_media') : t('e2ee.decrypting_media')}</span>
          </>
        )}
      </div>
    )
  }

  const finalUrl = resolvedUrl ?? attachment.url

  if (attachment.resourceType === 'Image') {
    const thumbUrl = isEncrypted ? finalUrl : attachment.thumbnailUrl ?? finalUrl
    return (
      <button
        type="button"
        onClick={() => {
          if (onOpenImage) {
            onOpenImage(attachment.mediaId, finalUrl)
            return
          }
          imageViewer.openImage({
            url: finalUrl,
            caption,
            senderName,
            createdAt: messageCreatedAt,
            messageId,
          })
        }}
        className="group/img relative block max-w-full overflow-hidden rounded-xl focus:outline-none focus:ring-2 focus:ring-sky-500"
      >
        <img
          src={thumbUrl}
          alt={displayFilename}
          loading="lazy"
          className="max-h-72 w-auto max-w-full rounded-xl object-cover transition-transform duration-200 group-hover/img:scale-[1.02]"
        />
        <ImageZoomBadge />
      </button>
    )
  }

  if (attachment.resourceType === 'Video') {
    return (
      <button
        type="button"
        onClick={() =>
          mediaPreview.openPreview({
            kind: 'Video',
            url: finalUrl,
            filename: displayFilename,
            mimeType: displayMimeType,
            sizeBytes: displaySizeBytes,
            durationSeconds: displayDuration,
            width: attachment.width,
            height: attachment.height,
            senderName,
            createdAt: messageCreatedAt,
          })
        }
        className="group/vid relative block w-full max-w-[300px] overflow-hidden rounded-xl bg-black focus:outline-none focus:ring-2 focus:ring-sky-500"
      >
        <video
          src={finalUrl}
          muted
          playsInline
          preload="metadata"
          className="max-h-64 w-full object-cover opacity-90 transition group-hover/vid:opacity-100"
        />
        <span className="pointer-events-none absolute inset-0 flex items-center justify-center">
          <span className="flex h-11 w-11 items-center justify-center rounded-full bg-black/60 text-white shadow-lg transition group-hover/vid:scale-110">
            <Play className="ml-0.5 h-5 w-5 fill-current" />
          </span>
        </span>
        {typeof displayDuration === 'number' && displayDuration > 0 && (
          <span className="pointer-events-none absolute bottom-2 right-2 rounded bg-black/75 px-1.5 py-0.5 text-[11px] font-medium text-white">
            {formatDuration(displayDuration)}
          </span>
        )}
      </button>
    )
  }

  const badge = getFileBadge(displayFilename, displayMimeType)
  const isPdf =
    displayMimeType === 'application/pdf' || displayFilename.toLowerCase().endsWith('.pdf')

  return (
    <div
      className={`flex min-w-[220px] max-w-[300px] items-center gap-2.5 rounded-xl border p-2.5 ${
        isMine
          ? 'border-white/25 bg-white/15 text-white'
          : 'border-slate-200 bg-slate-50 text-slate-800 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-100'
      }`}
    >
      <div
        className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-lg text-[10px] font-bold ${
          isMine ? 'bg-white/20 text-white' : badge.badgeClass
        }`}
      >
        {badge.label || <FileText className="h-4 w-4" />}
      </div>
      <div className="min-w-0 flex-1">
        <p className="truncate text-xs font-semibold" title={displayFilename}>
          {displayFilename}
        </p>
        {typeof displaySizeBytes === 'number' && displaySizeBytes > 0 && (
          <p className={`text-[11px] ${isMine ? 'text-sky-100/90' : 'text-slate-500 dark:text-slate-400'}`}>
            {formatFileSize(displaySizeBytes)}
          </p>
        )}
      </div>
      <div className="flex shrink-0 items-center gap-1">
        {isPdf && (
          <button
            type="button"
            onClick={() =>
              mediaPreview.openPreview({
                kind: 'File',
                url: finalUrl,
                filename: displayFilename,
                mimeType: displayMimeType,
                sizeBytes: displaySizeBytes,
                senderName,
                createdAt: messageCreatedAt,
              })
            }
            title={t('media.preview')}
            aria-label={t('media.preview')}
            className={`rounded-lg p-1.5 transition ${
              isMine ? 'hover:bg-white/20' : 'hover:bg-slate-200 dark:hover:bg-slate-800'
            }`}
          >
            <Eye className="h-4 w-4" />
          </button>
        )}
        <button
          type="button"
          onClick={() => void triggerFileDownload(finalUrl, displayFilename)}
          title={t('media.download')}
          aria-label={t('media.download')}
          className={`rounded-lg p-1.5 transition ${
            isMine ? 'hover:bg-white/20' : 'hover:bg-slate-200 dark:hover:bg-slate-800'
          }`}
        >
          <Download className="h-4 w-4" />
        </button>
      </div>
    </div>
  )
}

function CallRecordingsPanel({ callId, isMine }: { callId: string; isMine: boolean }) {
  const { t } = useTranslation()
  const [open, setOpen] = useState(false)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState(false)
  const [items, setItems] = useState<CallRecordingDto[] | null>(null)

  const handleToggle = async () => {
    const next = !open
    setOpen(next)
    if (!next || items !== null || loading) {
      return
    }

    setLoading(true)
    setError(false)
    try {
      const list = await callsApi.recordings(callId)
      setItems(list)
    } catch {
      setError(true)
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="pt-0.5">
      <button
        type="button"
        onClick={() => void handleToggle()}
        className={`inline-flex items-center gap-1.5 rounded-lg px-2 py-1 text-xs font-semibold transition ${
          isMine
            ? 'bg-white/15 text-white hover:bg-white/25'
            : 'border border-slate-200 bg-slate-100 text-slate-700 hover:bg-slate-200 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 dark:hover:bg-slate-700'
        }`}
      >
        <Disc className="h-3.5 w-3.5" />
        <span>{t('call.recordings_button')}</span>
      </button>

      {open && (
        <div
          className={`mt-2 space-y-2 rounded-xl p-2.5 text-xs ${
            isMine
              ? 'bg-white/15 text-white'
              : 'border border-slate-200 bg-slate-50 text-slate-700 dark:border-slate-700 dark:bg-slate-900/60 dark:text-slate-200'
          }`}
        >
          {loading ? (
            <p className="flex items-center gap-1.5 opacity-80">
              <Loader2 className="h-3.5 w-3.5 animate-spin" />
              {t('call.recordings_loading')}
            </p>
          ) : error ? (
            <p className="opacity-85">{t('errors.INTERNAL_ERROR')}</p>
          ) : !items || items.length === 0 ? (
            <p className="opacity-80">{t('call.recordings_empty')}</p>
          ) : (
            items.map((rec) => (
              <div key={rec.id} className="space-y-1.5 border-b border-current/10 pb-2 last:border-b-0 last:pb-0">
                <div className="flex items-center justify-between gap-2">
                  <span className="truncate font-medium">
                    {t('call.recordings_started_by', {
                      name: rec.startedByDisplayName || t('call.you'),
                    })}
                  </span>
                  {rec.durationSeconds !== null && (
                    <span className="shrink-0 opacity-80">{formatDuration(rec.durationSeconds)}</span>
                  )}
                </div>

                {rec.status === 'Completed' && rec.fileUrl ? (
                  <div className="space-y-1.5">
                    <audio controls preload="none" src={rec.fileUrl} className="h-8 w-full max-w-[260px]" />
                    <a
                      href={rec.fileUrl}
                      target="_blank"
                      rel="noreferrer"
                      download={`recording-${rec.id}.mp4`}
                      className="inline-flex items-center gap-1 font-semibold underline underline-offset-2 opacity-90 hover:opacity-100"
                    >
                      <Download className="h-3 w-3" />
                      {t('call.recordings_download')}
                    </a>
                  </div>
                ) : rec.status === 'Failed' ? (
                  <p className="opacity-80">{t('call.recordings_failed')}</p>
                ) : (
                  <p className="flex items-center gap-1.5 opacity-80">
                    <Loader2 className="h-3 w-3 animate-spin" />
                    {t('call.recording_processing')}
                  </p>
                )}
              </div>
            ))
          )}
        </div>
      )}
    </div>
  )
}
