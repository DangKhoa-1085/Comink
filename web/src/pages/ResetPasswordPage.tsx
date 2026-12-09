import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { CheckCircle2, Eye, EyeOff, KeyRound } from 'lucide-react'
import { authApi } from '../api/auth'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { resetPasswordSchema, type ResetPasswordFormValues } from '../lib/validation'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, FieldError, Label } from '../components/ui/Feedback'

/** Trang đặt lại mật khẩu từ liên kết email (`/reset-password?email=...&token=...`). */
export function ResetPasswordPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const email = params.get('email') ?? ''
  const token = params.get('token') ?? ''
  const [showNew, setShowNew] = useState(false)
  const [showConfirm, setShowConfirm] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [errorCode, setErrorCode] = useState<string | null>(null)
  const [done, setDone] = useState(false)

  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<ResetPasswordFormValues>({
    resolver: zodResolver(resetPasswordSchema),
    defaultValues: { newPassword: '', confirmPassword: '' },
  })

  const onSubmit = async (values: ResetPasswordFormValues) => {
    setErrorCode(null)
    setSubmitting(true)
    try {
      await authApi.resetPassword({
        email,
        token,
        newPassword: values.newPassword,
      })
      setDone(true)
      toast.success(t('auth.reset_success'))
    } catch (err) {
      setErrorCode(err instanceof ApiError ? err.code : 'INTERNAL_ERROR')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div className="mx-auto max-w-md py-8">
      <Card className="p-6 sm:p-8">
        <div className="mb-4 flex items-center gap-3">
          <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
            <KeyRound className="h-5 w-5" />
          </span>
          <div>
            <h1 className="text-xl font-bold text-slate-900 dark:text-slate-100">
              {t('auth.reset_title')}
            </h1>
            <p className="text-xs text-slate-500 dark:text-slate-400">{email || t('auth.reset_subtitle')}</p>
          </div>
        </div>

        {!email || !token ? (
          <div className="space-y-4">
            <Alert variant="error">{translateErrorCode(t, 'AUTH_INVALID_TOKEN')}</Alert>
            <Link to="/forgot-password" className="block">
              <Button variant="outline" className="w-full">
                {t('auth.forgot_title')}
              </Button>
            </Link>
          </div>
        ) : done ? (
          <div className="space-y-4 text-center">
            <span className="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300">
              <CheckCircle2 className="h-6 w-6" />
            </span>
            <p className="text-sm text-slate-600 dark:text-slate-300">{t('auth.reset_success_desc')}</p>
            <Button className="w-full" onClick={() => navigate('/login')}>
              {t('nav.login')}
            </Button>
          </div>
        ) : (
          <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
            {errorCode && <Alert variant="error">{translateErrorCode(t, errorCode)}</Alert>}

            <div>
              <Label htmlFor="newPassword">{t('auth.new_password')}</Label>
              <div className="relative">
                <Input
                  id="newPassword"
                  type={showNew ? 'text' : 'password'}
                  autoComplete="new-password"
                  className="pr-10"
                  invalid={Boolean(errors.newPassword)}
                  {...register('newPassword')}
                />
                <button
                  type="button"
                  onClick={() => setShowNew((prev) => !prev)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-lg p-1 text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
                  aria-label={t('auth.new_password')}
                >
                  {showNew ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                </button>
              </div>
              <FieldError>{errors.newPassword ? t(errors.newPassword.message ?? '') : null}</FieldError>
              <p className="mt-1 text-xs text-slate-400">{t('auth.password_hint')}</p>
            </div>

            <div>
              <Label htmlFor="confirmPassword">{t('auth.confirm_password')}</Label>
              <div className="relative">
                <Input
                  id="confirmPassword"
                  type={showConfirm ? 'text' : 'password'}
                  autoComplete="new-password"
                  className="pr-10"
                  invalid={Boolean(errors.confirmPassword)}
                  {...register('confirmPassword')}
                />
                <button
                  type="button"
                  onClick={() => setShowConfirm((prev) => !prev)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-lg p-1 text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
                  aria-label={t('auth.confirm_password')}
                >
                  {showConfirm ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                </button>
              </div>
              <FieldError>{errors.confirmPassword ? t(errors.confirmPassword.message ?? '') : null}</FieldError>
            </div>

            <Button type="submit" className="w-full" disabled={submitting}>
              {submitting ? t('common.saving') : t('auth.reset_submit')}
            </Button>
          </form>
        )}
      </Card>
    </div>
  )
}
