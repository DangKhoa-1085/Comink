import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { KeyRound, Loader2, Lock, RotateCcw, ShieldCheck, X } from 'lucide-react'
import { e2eeApi } from '../../api/e2ee'
import { e2eeManager } from '../../lib/e2eeManager'
import { useE2eeStore } from '../../stores/e2eeStore'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Alert, Spinner } from '../ui/Feedback'

const PIN_PATTERN = /^\d{6}$/

/**
 * Hộp thoại thiết lập hoặc mở khóa mã PIN E2EE 6 chữ số để đồng bộ khóa giữa Web và Mobile.
 * Khi tài khoản chưa có khóa (lần đầu), người dùng tạo PIN 6 số; trên thiết bị mới, chỉ cần nhập PIN đã đặt.
 */
export function E2eePinModal({
  userId,
  mode,
  onClose,
}: {
  userId: string
  mode: 'setup' | 'unlock'
  onClose?: () => void
}) {
  const { t } = useTranslation()
  const [pin, setPin] = useState('')
  const [confirmPin, setConfirmPin] = useState('')
  const [resetMode, setResetMode] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [errorMsg, setErrorMsg] = useState<string | null>(null)

  const isCreating = mode === 'setup' || resetMode

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault()
    setErrorMsg(null)

    if (!PIN_PATTERN.test(pin)) {
      setErrorMsg(t('e2ee.pin_format_error'))
      return
    }

    if (isCreating && pin !== confirmPin) {
      setErrorMsg(t('e2ee.pin_mismatch'))
      return
    }

    setSubmitting(true)
    try {
      if (mode === 'setup') {
        await e2eeManager.setupWithPin(userId, pin)
        toast.success(t('e2ee.setup_success'))
      } else if (resetMode) {
        await e2eeManager.resetWithNewPin(userId, pin)
        toast.success(t('e2ee.reset_success'))
      } else {
        await e2eeManager.unlockWithPin(userId, pin)
        toast.success(t('e2ee.unlock_success'))
      }
      onClose?.()
    } catch {
      setErrorMsg(isCreating ? t('e2ee.setup_failed') : t('e2ee.unlock_failed'))
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div
      role="dialog"
      aria-modal="true"
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
    >
      <div className="w-full max-w-md space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-2xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="flex items-start justify-between gap-3">
          <div className="flex items-center gap-3">
            <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-400">
              {isCreating ? <ShieldCheck className="h-5 w-5" /> : <KeyRound className="h-5 w-5" />}
            </span>
            <div>
              <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
                {resetMode
                  ? t('e2ee.reset_title')
                  : mode === 'setup'
                    ? t('e2ee.setup_title')
                    : t('e2ee.unlock_title')}
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                {resetMode
                  ? t('e2ee.reset_desc')
                  : mode === 'setup'
                    ? t('e2ee.setup_desc')
                    : t('e2ee.unlock_desc')}
              </p>
            </div>
          </div>

          {onClose && (
            <button
              type="button"
              onClick={onClose}
              aria-label={t('common.close')}
              className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800"
            >
              <X className="h-4 w-4" />
            </button>
          )}
        </div>

        {resetMode && <Alert variant="error">{t('e2ee.reset_warning')}</Alert>}
        {errorMsg && <Alert variant="error">{errorMsg}</Alert>}

        <form onSubmit={(e) => void handleSubmit(e)} className="space-y-3">
          <div>
            <label className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-200">
              {t('e2ee.pin_label')}
            </label>
            <input
              type="password"
              inputMode="numeric"
              autoFocus
              maxLength={6}
              value={pin}
              onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
              placeholder="••••••"
              className="h-11 w-full rounded-xl border border-slate-200 bg-slate-50 px-3.5 text-center font-mono text-lg tracking-[0.4em] outline-none focus:border-emerald-500 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
            />
          </div>

          {isCreating && (
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700 dark:text-slate-200">
                {t('e2ee.confirm_pin_label')}
              </label>
              <input
                type="password"
                inputMode="numeric"
                maxLength={6}
                value={confirmPin}
                onChange={(e) => setConfirmPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
                placeholder="••••••"
                className="h-11 w-full rounded-xl border border-slate-200 bg-slate-50 px-3.5 text-center font-mono text-lg tracking-[0.4em] outline-none focus:border-emerald-500 focus:bg-white dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
              />
            </div>
          )}

          <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
            {mode === 'unlock' && !resetMode ? (
              <button
                type="button"
                onClick={() => {
                  setResetMode(true)
                  setPin('')
                  setConfirmPin('')
                  setErrorMsg(null)
                }}
                className="inline-flex items-center gap-1 text-xs font-medium text-rose-600 hover:underline dark:text-rose-400"
              >
                <RotateCcw className="h-3.5 w-3.5" />
                {t('e2ee.forgot_pin_reset')}
              </button>
            ) : resetMode ? (
              <button
                type="button"
                onClick={() => {
                  setResetMode(false)
                  setPin('')
                  setConfirmPin('')
                  setErrorMsg(null)
                }}
                className="text-xs font-medium text-slate-500 hover:underline"
              >
                {t('e2ee.back_to_unlock')}
              </button>
            ) : (
              <span />
            )}

            <Button type="submit" disabled={submitting}>
              {submitting && <Loader2 className="h-4 w-4 animate-spin" />}
              {resetMode
                ? t('e2ee.reset_submit')
                : mode === 'setup'
                  ? t('e2ee.setup_submit')
                  : t('e2ee.unlock_submit')}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

/**
 * Hộp thoại kiểm tra mã vân tay bảo mật (Safety Number) của các thành viên trong hội thoại.
 */
export function E2eeSafetyModal({
  conversationId,
  onClose,
}: {
  conversationId: string
  onClose: () => void
}) {
  const { t } = useTranslation()
  const myFingerprint = useE2eeStore((s) => s.fingerprint)

  const keysQuery = useQuery({
    queryKey: ['e2ee', 'conversation-keys', conversationId],
    queryFn: () => e2eeApi.getConversationKeys(conversationId),
  })

  return (
    <div
      role="dialog"
      aria-modal="true"
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
    >
      <div className="w-full max-w-lg space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-2xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="flex items-start justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-400">
              <Lock className="h-4 w-4" />
            </span>
            <div>
              <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
                {t('e2ee.safety_title')}
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                {t('e2ee.safety_desc')}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onClose}
            aria-label={t('common.close')}
            className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        {keysQuery.isLoading ? (
          <div className="flex items-center justify-center gap-2 py-8 text-xs text-slate-500">
            <Spinner /> {t('common.loading')}
          </div>
        ) : keysQuery.data ? (
          <div className="space-y-3">
            <div className="flex items-center justify-between rounded-xl bg-emerald-50/70 px-3 py-2 text-xs text-emerald-800 dark:bg-emerald-500/10 dark:text-emerald-300">
              <span>{t('e2ee.key_version_label')}</span>
              <span className="font-mono font-bold">v{keysQuery.data.currentKeyVersion || 1}</span>
            </div>

            <div className="max-h-72 space-y-2 overflow-y-auto pr-1">
              {keysQuery.data.members.map((member) => (
                <div
                  key={member.userId}
                  className="rounded-xl border border-slate-200/80 bg-slate-50/70 p-3 dark:border-slate-800 dark:bg-[#1A2234]"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-xs font-bold text-slate-800 dark:text-slate-100">
                      {member.displayName}
                    </span>
                    <span
                      className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                        member.publicKeyJwk
                          ? 'bg-emerald-100 text-emerald-700 dark:bg-emerald-500/20 dark:text-emerald-300'
                          : 'bg-amber-100 text-amber-700 dark:bg-amber-500/20 dark:text-amber-300'
                      }`}
                    >
                      {member.publicKeyJwk ? t('e2ee.member_ready') : t('e2ee.member_pending')}
                    </span>
                  </div>
                  <p className="mt-1.5 font-mono text-[11px] tracking-wider text-slate-500 dark:text-slate-400">
                    {member.keyFingerprint || myFingerprint || t('e2ee.no_fingerprint')}
                  </p>
                </div>
              ))}
            </div>
          </div>
        ) : (
          <Alert variant="error">{t('common.error_title')}</Alert>
        )}

        <div className="flex justify-end">
          <Button variant="outline" size="sm" onClick={onClose}>
            {t('common.close')}
          </Button>
        </div>
      </div>
    </div>
  )
}
