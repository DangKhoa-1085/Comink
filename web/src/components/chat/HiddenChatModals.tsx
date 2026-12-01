import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, KeyRound, Lock, Trash2, Users, X } from 'lucide-react'
import { conversationsApi, type ConversationSummary } from '../../api/conversations'
import { Avatar } from '../social/Avatar'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'
import { Alert } from '../ui/Feedback'
import { toast } from '../../stores/toastStore'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { timeAgo } from '../../lib/format'

const PIN_PATTERN = /^\d{4}$/

function normalizePin(value: string): string {
  return value.replace(/\D/g, '').slice(0, 4)
}

interface HiddenPinSetupModalProps {
  conversationId: string
  conversationName: string
  onClose: () => void
  onHiddenSuccess: () => void
}

/** Thiết lập mã PIN 4 chữ số cho lần đầu ẩn một cuộc trò chuyện. */
export function HiddenPinSetupModal({
  conversationId,
  conversationName,
  onClose,
  onHiddenSuccess,
}: HiddenPinSetupModalProps) {
  const { t } = useTranslation()
  const [pin, setPin] = useState('')
  const [confirmPin, setConfirmPin] = useState('')
  const [formError, setFormError] = useState<string | null>(null)

  const hideMutation = useMutation({
    mutationFn: (validPin: string) => conversationsApi.setHidden(conversationId, true, validPin),
    onSuccess: () => {
      toast.success(t('chat.actions.hidden_success'))
      onHiddenSuccess()
      onClose()
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      setFormError(translateErrorCode(t, code))
    },
  })

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault()
    setFormError(null)
    if (!PIN_PATTERN.test(pin)) {
      setFormError(t('chat.hidden.pin_format_error'))
      return
    }
    if (pin !== confirmPin) {
      setFormError(t('chat.hidden.pin_mismatch'))
      return
    }
    hideMutation.mutate(pin)
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
    >
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-sm rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]"
      >
        <div className="mb-3 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-sky-100 text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
              <Lock className="h-4 w-4" />
            </span>
            <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {t('chat.hidden.setup_title')}
            </h2>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700 dark:hover:bg-slate-800"
            aria-label={t('common.close')}
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <p className="mb-4 text-xs leading-relaxed text-slate-500 dark:text-slate-400">
          {t('chat.hidden.setup_desc', { name: conversationName })}
        </p>

        <div className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-300">
              {t('chat.hidden.pin_label')}
            </label>
            <Input
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
              value={pin}
              onChange={(e) => setPin(normalizePin(e.target.value))}
              placeholder="••••"
              className="text-center text-lg tracking-[0.5em]"
              autoFocus
            />
          </div>

          <div>
            <label className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-300">
              {t('chat.hidden.confirm_pin_label')}
            </label>
            <Input
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
              value={confirmPin}
              onChange={(e) => setConfirmPin(normalizePin(e.target.value))}
              placeholder="••••"
              className="text-center text-lg tracking-[0.5em]"
            />
          </div>

          {formError && <Alert variant="error">{formError}</Alert>}
        </div>

        <div className="mt-5 flex justify-end gap-2">
          <Button type="button" variant="outline" size="sm" onClick={onClose}>
            {t('common.cancel')}
          </Button>
          <Button type="submit" size="sm" disabled={hideMutation.isPending}>
            {hideMutation.isPending ? t('common.saving') : t('chat.hidden.setup_submit')}
          </Button>
        </div>
      </form>
    </div>
  )
}

interface HiddenConversationsModalProps {
  hasPin: boolean
  onClose: () => void
  onSelectConversation: (conversationId: string) => void
  onUpdated: () => void
}

/** Hộp thoại nhập PIN 4 chữ số để mở danh sách cuộc trò chuyện đã ẩn và đổi mã PIN. */
export function HiddenConversationsModal({
  hasPin,
  onClose,
  onSelectConversation,
  onUpdated,
}: HiddenConversationsModalProps) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()

  const [pin, setPin] = useState('')
  const [unlockedItems, setUnlockedItems] = useState<ConversationSummary[] | null>(null)
  const [unlockError, setUnlockError] = useState<string | null>(null)

  const [changingPin, setChangingPin] = useState(false)
  const [currentPin, setCurrentPin] = useState('')
  const [newPin, setNewPin] = useState('')
  const [confirmNewPin, setConfirmNewPin] = useState('')
  const [changePinError, setChangePinError] = useState<string | null>(null)

  const unlockMutation = useMutation({
    mutationFn: (validPin: string) => conversationsApi.unlockHidden(validPin),
    onSuccess: (items) => {
      setUnlockedItems(items)
      setUnlockError(null)
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      setUnlockError(translateErrorCode(t, code))
    },
  })

  const unhideMutation = useMutation({
    mutationFn: (conversationId: string) => conversationsApi.setHidden(conversationId, false),
    onSuccess: (_, conversationId) => {
      setUnlockedItems((prev) => (prev ? prev.filter((item) => item.id !== conversationId) : prev))
      toast.success(t('chat.actions.unhidden_success'))
      onUpdated()
      void queryClient.invalidateQueries({ queryKey: ['conversations'] })
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const changePinMutation = useMutation({
    mutationFn: () => conversationsApi.changeHiddenPin(currentPin, newPin),
    onSuccess: () => {
      toast.success(t('chat.hidden.pin_changed'))
      setPin(newPin)
      setChangingPin(false)
      setCurrentPin('')
      setNewPin('')
      setConfirmNewPin('')
      setChangePinError(null)
    },
    onError: (error) => {
      const code = error instanceof ApiError ? error.code : 'INTERNAL_ERROR'
      setChangePinError(translateErrorCode(t, code))
    },
  })

  const handleUnlockSubmit = (event: FormEvent) => {
    event.preventDefault()
    setUnlockError(null)
    if (!PIN_PATTERN.test(pin)) {
      setUnlockError(t('chat.hidden.pin_format_error'))
      return
    }
    unlockMutation.mutate(pin)
  }

  const handleChangePinSubmit = (event: FormEvent) => {
    event.preventDefault()
    setChangePinError(null)
    if (!PIN_PATTERN.test(currentPin) || !PIN_PATTERN.test(newPin)) {
      setChangePinError(t('chat.hidden.pin_format_error'))
      return
    }
    if (newPin !== confirmNewPin) {
      setChangePinError(t('chat.hidden.pin_mismatch'))
      return
    }
    changePinMutation.mutate()
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
    >
      <div className="w-full max-w-md rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="mb-3 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-sky-100 text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
              <EyeOff className="h-4 w-4" />
            </span>
            <div>
              <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
                {t('chat.hidden.drawer_title')}
              </h2>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700 dark:hover:bg-slate-800"
            aria-label={t('common.close')}
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        {!hasPin ? (
          <div className="space-y-4">
            <p className="rounded-xl bg-slate-50 p-4 text-xs leading-relaxed text-slate-600 dark:bg-slate-800/60 dark:text-slate-300">
              {t('chat.hidden.no_pin_hint')}
            </p>
            <div className="flex justify-end">
              <Button size="sm" onClick={onClose}>
                {t('common.close')}
              </Button>
            </div>
          </div>
        ) : unlockedItems === null ? (
          <form onSubmit={handleUnlockSubmit} className="space-y-4">
            <p className="text-xs leading-relaxed text-slate-500 dark:text-slate-400">
              {t('chat.hidden.enter_pin_desc')}
            </p>

            <div>
              <Input
                type="password"
                inputMode="numeric"
                autoComplete="off"
                maxLength={4}
                value={pin}
                onChange={(e) => setPin(normalizePin(e.target.value))}
                placeholder="••••"
                className="text-center text-lg tracking-[0.5em]"
                autoFocus
              />
            </div>

            {unlockError && <Alert variant="error">{unlockError}</Alert>}

            <div className="flex justify-end gap-2">
              <Button type="button" variant="outline" size="sm" onClick={onClose}>
                {t('common.cancel')}
              </Button>
              <Button type="submit" size="sm" disabled={unlockMutation.isPending}>
                {unlockMutation.isPending ? t('common.loading') : t('chat.hidden.unlock_submit')}
              </Button>
            </div>
          </form>
        ) : changingPin ? (
          <form onSubmit={handleChangePinSubmit} className="space-y-3">
            <p className="text-xs font-semibold text-slate-700 dark:text-slate-200">
              {t('chat.hidden.change_pin_title')}
            </p>
            <Input
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
              value={currentPin}
              onChange={(e) => setCurrentPin(normalizePin(e.target.value))}
              placeholder={t('chat.hidden.current_pin_placeholder')}
            />
            <Input
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
              value={newPin}
              onChange={(e) => setNewPin(normalizePin(e.target.value))}
              placeholder={t('chat.hidden.new_pin_placeholder')}
            />
            <Input
              type="password"
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
              value={confirmNewPin}
              onChange={(e) => setConfirmNewPin(normalizePin(e.target.value))}
              placeholder={t('chat.hidden.confirm_pin_label')}
            />
            {changePinError && <Alert variant="error">{changePinError}</Alert>}
            <div className="flex justify-end gap-2 pt-1">
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => {
                  setChangingPin(false)
                  setChangePinError(null)
                }}
              >
                {t('common.cancel')}
              </Button>
              <Button type="submit" size="sm" disabled={changePinMutation.isPending}>
                {changePinMutation.isPending ? t('common.saving') : t('common.save')}
              </Button>
            </div>
          </form>
        ) : (
          <div className="space-y-3">
            {unlockedItems.length === 0 ? (
              <p className="rounded-xl border border-dashed border-slate-200 p-6 text-center text-xs text-slate-500 dark:border-slate-700 dark:text-slate-400">
                {t('chat.hidden.empty_list')}
              </p>
            ) : (
              <ul className="max-h-72 space-y-1.5 overflow-y-auto pr-1">
                {unlockedItems.map((conv) => {
                  const isGroup = conv.type === 'Group'
                  const title = isGroup
                    ? conv.title || t('chat.group')
                    : conv.peer?.displayName || conv.peer?.userName || t('chat.title')
                  return (
                    <li
                      key={conv.id}
                      className="flex items-center justify-between gap-2 rounded-xl border border-slate-100 p-2 hover:bg-slate-50 dark:border-slate-800 dark:hover:bg-[#1A2234]"
                    >
                      <button
                        type="button"
                        onClick={() => {
                          onSelectConversation(conv.id)
                          onClose()
                        }}
                        className="flex min-w-0 flex-1 items-center gap-2.5 text-left"
                      >
                        {isGroup ? (
                          conv.avatarUrl ? (
                            <Avatar name={title} url={conv.avatarUrl} size="sm" />
                          ) : (
                            <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-sky-100 text-sky-700 dark:bg-sky-500/20 dark:text-sky-300">
                              <Users className="h-4 w-4" />
                            </span>
                          )
                        ) : (
                          <Avatar name={title} url={conv.peer?.avatarUrl ?? null} size="sm" />
                        )}
                        <div className="min-w-0 flex-1">
                          <div className="flex items-center gap-2">
                            <p className="truncate text-sm font-semibold text-slate-900 dark:text-slate-100">
                              {title}
                            </p>
                            {conv.unreadCount > 0 && (
                              <span className="rounded-full bg-sky-600 px-1.5 py-0.5 text-[10px] font-bold text-white">
                                {conv.unreadCount}
                              </span>
                            )}
                          </div>
                          <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                            {conv.lastMessage?.preview || t('chat.no_message_yet')}
                            {conv.lastMessage
                              ? ` · ${timeAgo(conv.lastMessage.createdAt, i18n.language)}`
                              : ''}
                          </p>
                        </div>
                      </button>
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={unhideMutation.isPending}
                        onClick={() => unhideMutation.mutate(conv.id)}
                      >
                        <Eye className="h-3.5 w-3.5" />
                        <span>{t('chat.hidden.unhide_btn')}</span>
                      </Button>
                    </li>
                  )
                })}
              </ul>
            )}

            <div className="flex items-center justify-between border-t border-slate-100 pt-3 dark:border-slate-800">
              <button
                type="button"
                onClick={() => {
                  setCurrentPin(pin)
                  setChangingPin(true)
                }}
                className="inline-flex items-center gap-1.5 text-xs font-semibold text-sky-600 hover:text-sky-700 dark:text-sky-400"
              >
                <KeyRound className="h-3.5 w-3.5" />
                <span>{t('chat.hidden.change_pin_btn')}</span>
              </button>
              <Button size="sm" variant="outline" onClick={onClose}>
                {t('common.close')}
              </Button>
            </div>
          </div>
        )}
      </div>
    </div>
  )
}

interface DeleteConversationConfirmModalProps {
  conversationName: string
  isDeleting: boolean
  onCancel: () => void
  onConfirm: () => void
}

/** Hộp thoại xác nhận xóa lịch sử hội thoại chỉ ở phía người dùng hiện tại. */
export function DeleteConversationConfirmModal({
  conversationName,
  isDeleting,
  onCancel,
  onConfirm,
}: DeleteConversationConfirmModalProps) {
  const { t } = useTranslation()

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
    >
      <div className="w-full max-w-sm rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="mb-3 flex items-center gap-2.5">
          <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-rose-100 text-rose-600 dark:bg-rose-500/15 dark:text-rose-400">
            <Trash2 className="h-4 w-4" />
          </span>
          <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
            {t('chat.actions.delete_confirm_title')}
          </h2>
        </div>

        <p className="text-xs leading-relaxed text-slate-600 dark:text-slate-300">
          {t('chat.actions.delete_confirm_desc', { name: conversationName })}
        </p>

        <div className="mt-5 flex justify-end gap-2">
          <Button type="button" variant="outline" size="sm" onClick={onCancel} disabled={isDeleting}>
            {t('common.cancel')}
          </Button>
          <Button
            type="button"
            variant="danger"
            size="sm"
            onClick={onConfirm}
            disabled={isDeleting}
          >
            {isDeleting ? t('common.deleting') : t('chat.actions.delete_confirm_submit')}
          </Button>
        </div>
      </div>
    </div>
  )
}
