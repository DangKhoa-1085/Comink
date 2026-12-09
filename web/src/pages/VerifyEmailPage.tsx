import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { CheckCircle2, MailCheck, XCircle } from 'lucide-react'
import { authApi } from '../api/auth'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { useAuthStore } from '../stores/authStore'
import { Button } from '../components/ui/Button'
import { Card, Spinner } from '../components/ui/Feedback'

/** Trang xử lý xác minh email từ đường dẫn gửi qua hộp thư (`/verify-email?userId=...&token=...`). */
export function VerifyEmailPage() {
  const { t } = useTranslation()
  const [params] = useSearchParams()
  const user = useAuthStore((state) => state.user)
  const setUser = useAuthStore((state) => state.setUser)
  const userId = params.get('userId') ?? ''
  const token = params.get('token') ?? ''

  const [status, setStatus] = useState<'loading' | 'success' | 'error'>(
    userId && token ? 'loading' : 'error',
  )
  const [errorCode, setErrorCode] = useState<string | null>(
    userId && token ? null : 'AUTH_INVALID_TOKEN',
  )

  useEffect(() => {
    if (!userId || !token) return
    let cancelled = false

    authApi
      .verifyEmail(userId, token)
      .then(() => {
        if (cancelled) return
        setStatus('success')
        if (user && user.id === userId) {
          setUser({ ...user, emailConfirmed: true })
        }
      })
      .catch((err) => {
        if (cancelled) return
        const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
        setErrorCode(code)
        setStatus('error')
      })

    return () => {
      cancelled = true
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [userId, token])

  return (
    <div className="mx-auto max-w-md py-10">
      <Card className="p-6 text-center sm:p-8">
        {status === 'loading' && (
          <div className="flex flex-col items-center gap-3 py-4">
            <Spinner className="h-8 w-8 text-sky-600 dark:text-sky-400" />
            <h1 className="text-lg font-bold">{t('auth.verifying_email')}</h1>
          </div>
        )}

        {status === 'success' && (
          <div className="space-y-4">
            <span className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300">
              <CheckCircle2 className="h-7 w-7" />
            </span>
            <h1 className="text-xl font-bold text-slate-900 dark:text-slate-100">
              {t('auth.verify_email_success_title')}
            </h1>
            <p className="text-sm text-slate-500 dark:text-slate-400">
              {t('auth.verify_email_success_desc')}
            </p>
            <div className="pt-2">
              <Link to={user ? '/' : '/login'}>
                <Button className="w-full">
                  <MailCheck className="h-4 w-4" />
                  {user ? t('common.back_home') : t('nav.login')}
                </Button>
              </Link>
            </div>
          </div>
        )}

        {status === 'error' && (
          <div className="space-y-4">
            <span className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300">
              <XCircle className="h-7 w-7" />
            </span>
            <h1 className="text-xl font-bold text-slate-900 dark:text-slate-100">
              {t('auth.verify_email_failed_title')}
            </h1>
            <p className="text-sm text-slate-500 dark:text-slate-400">
              {translateErrorCode(t, errorCode)}
            </p>
            <div className="pt-2">
              <Link to={user ? '/profile' : '/login'}>
                <Button variant="outline" className="w-full">
                  {user ? t('nav.profile') : t('nav.login')}
                </Button>
              </Link>
            </div>
          </div>
        )}
      </Card>
    </div>
  )
}
