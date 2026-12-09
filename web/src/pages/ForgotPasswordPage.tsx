import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { ArrowLeft, Mail, Send } from 'lucide-react'
import { authApi } from '../api/auth'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { forgotPasswordSchema, type ForgotPasswordFormValues } from '../lib/validation'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, FieldError, Label } from '../components/ui/Feedback'

/** Trang gửi yêu cầu đặt lại mật khẩu qua email. */
export function ForgotPasswordPage() {
  const { t } = useTranslation()
  const [sent, setSent] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [errorCode, setErrorCode] = useState<string | null>(null)

  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<ForgotPasswordFormValues>({
    resolver: zodResolver(forgotPasswordSchema),
    defaultValues: { email: '' },
  })

  const onSubmit = async (values: ForgotPasswordFormValues) => {
    setErrorCode(null)
    setSubmitting(true)
    try {
      await authApi.forgotPassword(values.email)
      setSent(true)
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
            <Mail className="h-5 w-5" />
          </span>
          <div>
            <h1 className="text-xl font-bold text-slate-900 dark:text-slate-100">
              {t('auth.forgot_title')}
            </h1>
            <p className="text-xs text-slate-500 dark:text-slate-400">{t('auth.forgot_subtitle')}</p>
          </div>
        </div>

        {errorCode && (
          <div className="mb-4">
            <Alert variant="error">{translateErrorCode(t, errorCode)}</Alert>
          </div>
        )}

        {sent ? (
          <div className="space-y-4">
            <Alert variant="success">{t('auth.forgot_sent_notice')}</Alert>
            <Link to="/login" className="block">
              <Button variant="outline" className="w-full">
                <ArrowLeft className="h-4 w-4" />
                {t('auth.back_to_login')}
              </Button>
            </Link>
          </div>
        ) : (
          <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
            <div>
              <Label htmlFor="email">{t('auth.email')}</Label>
              <Input
                id="email"
                type="email"
                autoComplete="email"
                invalid={Boolean(errors.email)}
                {...register('email')}
              />
              <FieldError>{errors.email ? t(errors.email.message ?? '') : null}</FieldError>
            </div>

            <Button type="submit" className="w-full" disabled={submitting}>
              <Send className="h-4 w-4" />
              {submitting ? t('common.loading') : t('auth.forgot_submit')}
            </Button>

            <div className="text-center">
              <Link
                to="/login"
                className="inline-flex items-center gap-1.5 text-xs font-semibold text-sky-600 hover:underline dark:text-sky-400"
              >
                <ArrowLeft className="h-3.5 w-3.5" />
                {t('auth.back_to_login')}
              </Link>
            </div>
          </form>
        )}
      </Card>
    </div>
  )
}
