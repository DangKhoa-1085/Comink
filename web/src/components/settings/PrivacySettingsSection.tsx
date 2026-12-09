import { useTranslation } from 'react-i18next'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Eye, Lock, MessageSquare, Phone, Shield } from 'lucide-react'
import { usersApi } from '../../api/users'
import type { AudienceScope, MyProfile, ProfileVisibility, Visibility } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'

interface PrivacySettingsSectionProps {
  profile: MyProfile
}

/** Khối cài đặt quyền riêng tư (6 thiết lập trong `user_settings`). */
export function PrivacySettingsSection({ profile }: PrivacySettingsSectionProps) {
  const { t } = useTranslation()
  const queryClient = useQueryClient()

  const mutation = useMutation({
    mutationFn: usersApi.updateSettings,
    onSuccess: (updated) => {
      queryClient.setQueryData(['profile', 'me', updated.id], updated)
      toast.success(t('profile.settings_success'))
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const profileVisibility: ProfileVisibility = profile.profileVisibility ?? 'Everyone'
  const defaultPostVisibility: Visibility = profile.defaultPostVisibility ?? 'Friends'
  const whoCanMessage: AudienceScope = profile.whoCanMessage ?? 'Friends'
  const whoCanCall: AudienceScope = profile.whoCanCall ?? 'Friends'
  const showOnlineStatus = profile.showOnlineStatus ?? true
  const showReadReceipts = profile.showReadReceipts ?? true

  return (
    <div className="space-y-3 border-t border-slate-100 pt-4 dark:border-slate-800">
      <div className="flex items-center gap-2">
        <Shield className="h-4 w-4 text-sky-600 dark:text-sky-400" />
        <h2 className="text-sm font-bold">{t('privacy.title')}</h2>
      </div>
      <p className="text-xs text-slate-500 dark:text-slate-400">{t('privacy.subtitle')}</p>

      <div className="space-y-2.5">
        <SelectRow
          icon={<Eye className="h-4 w-4 text-sky-600 dark:text-sky-400" />}
          label={t('privacy.profile_visibility')}
          desc={t('privacy.profile_visibility_desc')}
          value={profileVisibility}
          disabled={mutation.isPending}
          options={[
            { value: 'Everyone', label: t('privacy.scope_everyone') },
            { value: 'Friends', label: t('privacy.scope_friends') },
          ]}
          onChange={(val) => mutation.mutate({ profileVisibility: val as ProfileVisibility })}
        />

        <SelectRow
          icon={<Lock className="h-4 w-4 text-cyan-600 dark:text-cyan-400" />}
          label={t('privacy.default_post_visibility')}
          desc={t('privacy.default_post_visibility_desc')}
          value={defaultPostVisibility}
          disabled={mutation.isPending}
          options={[
            { value: 'Public', label: t('social.visibility_public') },
            { value: 'Friends', label: t('social.visibility_friends') },
            { value: 'OnlyMe', label: t('social.visibility_onlyme') },
          ]}
          onChange={(val) => mutation.mutate({ defaultPostVisibility: val as Visibility })}
        />

        <SelectRow
          icon={<MessageSquare className="h-4 w-4 text-blue-600 dark:text-blue-400" />}
          label={t('privacy.who_can_message')}
          desc={t('privacy.who_can_message_desc')}
          value={whoCanMessage}
          disabled={mutation.isPending}
          options={[
            { value: 'Everyone', label: t('privacy.scope_everyone') },
            { value: 'Friends', label: t('privacy.scope_friends') },
            { value: 'Nobody', label: t('privacy.scope_nobody') },
          ]}
          onChange={(val) => mutation.mutate({ whoCanMessage: val as AudienceScope })}
        />

        <SelectRow
          icon={<Phone className="h-4 w-4 text-emerald-600 dark:text-emerald-400" />}
          label={t('privacy.who_can_call')}
          desc={t('privacy.who_can_call_desc')}
          value={whoCanCall}
          disabled={mutation.isPending}
          options={[
            { value: 'Everyone', label: t('privacy.scope_everyone') },
            { value: 'Friends', label: t('privacy.scope_friends') },
            { value: 'Nobody', label: t('privacy.scope_nobody') },
          ]}
          onChange={(val) => mutation.mutate({ whoCanCall: val as AudienceScope })}
        />

        <ToggleRow
          label={t('privacy.show_online_status')}
          desc={t('privacy.show_online_status_desc')}
          checked={showOnlineStatus}
          disabled={mutation.isPending}
          onToggle={() => mutation.mutate({ showOnlineStatus: !showOnlineStatus })}
        />

        <ToggleRow
          label={t('privacy.show_read_receipts')}
          desc={t('privacy.show_read_receipts_desc')}
          checked={showReadReceipts}
          disabled={mutation.isPending}
          onToggle={() => mutation.mutate({ showReadReceipts: !showReadReceipts })}
        />
      </div>
    </div>
  )
}

function SelectRow({
  icon,
  label,
  desc,
  value,
  options,
  disabled,
  onChange,
}: {
  icon: React.ReactNode
  label: string
  desc: string
  value: string
  options: { value: string; label: string }[]
  disabled: boolean
  onChange: (value: string) => void
}) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-slate-50 p-3 dark:bg-[#1A2234]">
      <div className="flex min-w-0 flex-1 items-start gap-2.5">
        <span className="mt-0.5 shrink-0">{icon}</span>
        <div className="min-w-0">
          <p className="text-sm font-semibold text-slate-900 dark:text-slate-100">{label}</p>
          <p className="text-xs text-slate-500 dark:text-slate-400">{desc}</p>
        </div>
      </div>

      <select
        value={value}
        disabled={disabled}
        onChange={(e) => onChange(e.target.value)}
        aria-label={label}
        className="rounded-xl border border-slate-200 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 outline-none focus:ring-2 focus:ring-sky-500 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-100"
      >
        {options.map((opt) => (
          <option key={opt.value} value={opt.value}>
            {opt.label}
          </option>
        ))}
      </select>
    </div>
  )
}

function ToggleRow({
  label,
  desc,
  checked,
  disabled,
  onToggle,
}: {
  label: string
  desc: string
  checked: boolean
  disabled: boolean
  onToggle: () => void
}) {
  const { t } = useTranslation()
  return (
    <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-slate-50 p-3 dark:bg-[#1A2234]">
      <div className="min-w-0 flex-1">
        <p className="text-sm font-semibold text-slate-900 dark:text-slate-100">{label}</p>
        <p className="text-xs text-slate-500 dark:text-slate-400">{desc}</p>
      </div>
      <Button
        variant={checked ? 'primary' : 'outline'}
        size="sm"
        disabled={disabled}
        onClick={onToggle}
      >
        {checked ? t('nav.state_on') : t('nav.state_off')}
      </Button>
    </div>
  )
}
