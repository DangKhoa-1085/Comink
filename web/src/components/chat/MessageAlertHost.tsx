import { useEffect } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { MessageSquareText, X } from 'lucide-react'
import { Avatar } from '../social/Avatar'
import { useMessageAlertStore } from '../../stores/messageAlertStore'

const CONVERSATION_PATH_PREFIX = '/messages/'

/**
 * Thẻ thông báo tin nhắn nổi ở góc trên bên phải màn hình.
 * Bấm vào thẻ sẽ mở thẳng cuộc trò chuyện tương ứng; không đè lên ToastContainer ở góc dưới.
 */
export function MessageAlertHost() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const location = useLocation()
  const alerts = useMessageAlertStore((state) => state.alerts)
  const dismissAlert = useMessageAlertStore((state) => state.dismissAlert)

  // Khi người dùng đã mở đúng hội thoại đó, tự ẩn các thẻ alert còn sót của hội thoại này.
  useEffect(() => {
    if (!location.pathname.startsWith(CONVERSATION_PATH_PREFIX)) {
      return
    }

    const conversationId = location.pathname.slice(CONVERSATION_PATH_PREFIX.length).split('/')[0]
    if (conversationId) {
      useMessageAlertStore.getState().dismissConversation(conversationId)
    }
  }, [location.pathname])

  if (alerts.length === 0) {
    return null
  }

  return (
    <div
      aria-live="polite"
      className="pointer-events-none fixed left-3 right-3 top-4 z-50 flex flex-col gap-2.5 sm:left-auto sm:right-4 sm:w-96"
    >
      {alerts.map((alert) => (
        <div
          key={alert.id}
          role="status"
          className="pointer-events-auto relative flex items-start gap-3 overflow-hidden rounded-2xl border border-slate-200/90 bg-white/95 p-3.5 text-slate-900 shadow-xl backdrop-blur-md transition-all hover:border-sky-300 dark:border-slate-700/80 dark:bg-[#121826]/95 dark:text-slate-100 dark:hover:border-sky-500/50"
        >
          <span
            aria-hidden="true"
            className="absolute bottom-0 left-0 top-0 w-1 bg-sky-500 dark:bg-sky-400"
          />

          <button
            type="button"
            onClick={() => {
              dismissAlert(alert.id)
              navigate(`/messages/${alert.conversationId}`)
            }}
            className="flex min-w-0 flex-1 items-start gap-3 pl-1 text-left"
          >
            <div className="relative shrink-0">
              <Avatar name={alert.senderName} url={alert.senderAvatarUrl} size="sm" />
              <span className="absolute -bottom-0.5 -right-0.5 flex h-4 w-4 items-center justify-center rounded-full bg-sky-500 text-white ring-2 ring-white dark:ring-[#121826]">
                <MessageSquareText className="h-2.5 w-2.5" />
              </span>
            </div>

            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-1.5">
                <span className="truncate text-sm font-bold text-slate-900 dark:text-slate-100">
                  {alert.senderName}
                </span>
                {alert.groupTitle && (
                  <span className="max-w-[9rem] truncate rounded-md bg-sky-50 px-1.5 py-0.5 text-[11px] font-semibold text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
                    {alert.groupTitle}
                  </span>
                )}
                <span className="ml-auto shrink-0 text-[11px] font-medium text-slate-400 dark:text-slate-500">
                  {t('chat.alert_now')}
                </span>
              </div>
              <p className="mt-0.5 line-clamp-2 break-words text-xs leading-relaxed text-slate-600 dark:text-slate-300">
                {alert.preview}
              </p>
            </div>
          </button>

          <button
            type="button"
            onClick={() => dismissAlert(alert.id)}
            aria-label={t('chat.alert_dismiss')}
            className="shrink-0 rounded-lg p-1 text-slate-400 transition-colors hover:bg-slate-100 hover:text-slate-700 dark:hover:bg-slate-800 dark:hover:text-slate-200"
          >
            <X className="h-3.5 w-3.5" />
          </button>
        </div>
      ))}
    </div>
  )
}
