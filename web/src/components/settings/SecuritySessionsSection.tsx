import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import {
  CheckCircle2,
  Eye,
  EyeOff,
  KeyRound,
  Laptop,
  LogOut,
  MailWarning,
  Send,
  ShieldAlert,
} from 'lucide-react'
import { authApi } from '../../api/auth'
import type { MyProfile, UserSession } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { timeAgo } from '../../lib/format'
import { changePasswordSchema, type ChangePasswordFormValues } from '../../lib/validation'
import { useAuthStore } from '../../stores/authStore'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'
import { Alert, Card, FieldError, Label, Spinner } from '../ui/Feedback'

interface SecuritySessionsSectionProps {
  profile: MyProfile
}

/** Khối bảo mật tài khoản: trạng thái xác minh email, đổi mật khẩu và quản lý phiên đăng nhập. */
export function SecuritySessionsSection({ profile }: SecuritySessionsSectionProps) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const forceLogout = useAuthStore((state) => state.forceLogout)
  const [revokeOthersOnPwChange, setRevokeOthersOnPwChange] = useState(true)
  const [showCurrent, setShowCurrent] = useState(false)
  const [showNew, setShowNew] = useState(false)
  const [showConfirm, setShowConfirm] = useState(false)

  const sessionsQuery = useQuery<UserSession[]>({
    queryKey: ['auth', 'sessions', profile.id],
    queryFn: authApi.listSessions,
  })

  const resendMutation = useMutation({
    mutationFn: authApi.resendVerification,
    onSuccess: () => {
      toast.success(t('auth.resend_verification_success'))
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<ChangePasswordFormValues>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  })

  const changePasswordMutation = useMutation({
    mutationFn: (values: ChangePasswordFormValues) =>
      authApi.changePassword({
        currentPassword: values.currentPassword,
        newPassword: values.newPassword,
        revokeOtherSessions: revokeOthersOnPwChange,
      }),
    onSuccess: () => {
      reset()
      toast.success(t('auth.change_password_success'))
      void queryClient.invalidateQueries({ queryKey: ['auth', 'sessions', profile.id] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const revokeMutation = useMutation({
    mutationFn: async (session: UserSession) => {
      await authApi.revokeSession(session.sessionId)
      return session
    },
    onSuccess: (session) => {
      toast.success(t('sessions.revoked_one'))
      if (session.isCurrent) {
        forceLogout()
        return
      }
      void queryClient.invalidateQueries({ queryKey: ['auth', 'sessions', profile.id] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const revokeOthersMutation = useMutation({
    mutationFn: authApi.revokeOtherSessions,
    onSuccess: (res) => {
      toast.success(t('sessions.revoked_others', { count: res.revokedCount }))
      void queryClient.invalidateQueries({ queryKey: ['auth', 'sessions', profile.id] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const sessions = sessionsQuery.data ?? []
  const otherSessionsCount = sessions.filter((s) => !s.isCurrent).length

  return (
    <div className="space-y-4">
      {/* Trạng thái xác minh email */}
      <Card>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-start gap-3">
            {profile.emailConfirmed ? (
              <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300">
                <CheckCircle2 className="h-5 w-5" />
              </span>
            ) : (
              <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300">
                <MailWarning className="h-5 w-5" />
              </span>
            )}
            <div>
              <h2 className="text-sm font-bold text-slate-900 dark:text-slate-100">
                {profile.emailConfirmed ? t('auth.email_verified_badge') : t('auth.email_unverified_title')}
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                {profile.emailConfirmed
                  ? t('auth.email_verified_desc', { email: profile.email })
                  : t('auth.email_unverified_desc', { email: profile.email })}
              </p>
            </div>
          </div>

          {!profile.emailConfirmed && (
            <Button
              size="sm"
              variant="outline"
              disabled={resendMutation.isPending}
              onClick={() => resendMutation.mutate()}
            >
              <Send className="h-3.5 w-3.5" />
              {resendMutation.isPending ? t('common.loading') : t('auth.resend_verification_btn')}
            </Button>
          )}
        </div>
      </Card>

      {/* Đổi mật khẩu */}
      <Card>
        <div className="mb-4 flex items-center gap-2">
          <KeyRound className="h-4 w-4 text-sky-600 dark:text-sky-400" />
          <h2 className="text-base font-bold">{t('auth.change_password_title')}</h2>
        </div>

        <form
          onSubmit={handleSubmit((values) => changePasswordMutation.mutate(values))}
          noValidate
          className="space-y-3.5"
        >
          <div>
            <Label htmlFor="currentPassword">{t('auth.current_password')}</Label>
            <div className="relative">
              <Input
                id="currentPassword"
                type={showCurrent ? 'text' : 'password'}
                autoComplete="current-password"
                className="pr-10"
                invalid={Boolean(errors.currentPassword)}
                {...register('currentPassword')}
              />
              <button
                type="button"
                onClick={() => setShowCurrent((prev) => !prev)}
                className="absolute right-2.5 top-1/2 -translate-y-1/2 rounded-lg p-1 text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
                aria-label={t('auth.current_password')}
              >
                {showCurrent ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
              </button>
            </div>
            <FieldError>
              {errors.currentPassword ? t(errors.currentPassword.message ?? '') : null}
            </FieldError>
          </div>

          <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2">
            <div>
              <Label htmlFor="changeNewPassword">{t('auth.new_password')}</Label>
              <div className="relative">
                <Input
                  id="changeNewPassword"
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
            </div>

            <div>
              <Label htmlFor="changeConfirmPassword">{t('auth.confirm_password')}</Label>
              <div className="relative">
                <Input
                  id="changeConfirmPassword"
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
              <FieldError>
                {errors.confirmPassword ? t(errors.confirmPassword.message ?? '') : null}
              </FieldError>
            </div>
          </div>

          <label className="flex items-center gap-2 text-xs text-slate-600 dark:text-slate-300">
            <input
              type="checkbox"
              checked={revokeOthersOnPwChange}
              onChange={(e) => setRevokeOthersOnPwChange(e.target.checked)}
              className="rounded border-slate-300 text-sky-600 focus:ring-sky-500"
            />
            <span>{t('auth.revoke_others_on_pw_change')}</span>
          </label>

          <Button type="submit" size="sm" disabled={changePasswordMutation.isPending}>
            {changePasswordMutation.isPending ? t('common.saving') : t('auth.change_password_btn')}
          </Button>
        </form>
      </Card>

      {/* Danh sách phiên đăng nhập */}
      <Card>
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <Laptop className="h-4 w-4 text-sky-600 dark:text-sky-400" />
            <div>
              <h2 className="text-base font-bold">{t('sessions.title')}</h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">{t('sessions.subtitle')}</p>
            </div>
          </div>

          {otherSessionsCount > 0 && (
            <Button
              variant="outline"
              size="sm"
              disabled={revokeOthersMutation.isPending}
              onClick={() => revokeOthersMutation.mutate()}
            >
              <ShieldAlert className="h-3.5 w-3.5 text-rose-500" />
              {t('sessions.revoke_all_others')}
            </Button>
          )}
        </div>

        {sessionsQuery.isLoading ? (
          <div className="flex items-center gap-2 py-4 text-xs text-slate-500">
            <Spinner /> {t('common.loading')}
          </div>
        ) : sessionsQuery.isError ? (
          <Alert variant="error">{t('common.error_title')}</Alert>
        ) : sessions.length === 0 ? (
          <p className="py-3 text-xs text-slate-500">{t('sessions.empty')}</p>
        ) : (
          <div className="space-y-2.5">
            {sessions.map((session) => (
              <div
                key={session.sessionId}
                className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-slate-50 p-3 dark:bg-[#1A2234]"
              >
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <p className="truncate text-sm font-semibold text-slate-900 dark:text-slate-100">
                      {session.deviceName || t('sessions.unknown_device')}
                    </p>
                    {session.isCurrent && (
                      <span className="rounded-full bg-emerald-500/15 px-2 py-0.5 text-[11px] font-semibold text-emerald-700 dark:text-emerald-300">
                        {t('sessions.current_badge')}
                      </span>
                    )}
                  </div>
                  <p className="mt-0.5 truncate text-xs text-slate-500 dark:text-slate-400">
                    {(session.ipAddress || t('sessions.unknown_ip')) +
                      ' · ' +
                      timeAgo(session.createdAt, i18n.language)}
                  </p>
                </div>

                <Button
                  variant="ghost"
                  size="sm"
                  disabled={revokeMutation.isPending}
                  onClick={() => revokeMutation.mutate(session)}
                >
                  <LogOut className="h-3.5 w-3.5 text-rose-500" />
                  <span>{t('sessions.revoke_btn')}</span>
                </Button>
              </div>
            ))}
          </div>
        )}
      </Card>
    </div>
  )
}
