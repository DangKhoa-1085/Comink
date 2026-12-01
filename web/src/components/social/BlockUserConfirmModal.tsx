import { useTranslation } from 'react-i18next'
import { Ban } from 'lucide-react'
import { Button } from '../ui/Button'

interface BlockUserConfirmModalProps {
  displayName: string
  isBlocking: boolean
  onCancel: () => void
  onConfirm: () => void
}

/** Hộp thoại xác nhận chặn người dùng kèm tóm tắt các hệ quả 2 chiều. */
export function BlockUserConfirmModal({
  displayName,
  isBlocking,
  onCancel,
  onConfirm,
}: BlockUserConfirmModalProps) {
  const { t } = useTranslation()

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
    >
      <div className="w-full max-w-md rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="mb-3 flex items-center gap-3">
          <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-rose-100 text-rose-600 dark:bg-rose-500/15 dark:text-rose-400">
            <Ban className="h-5 w-5" />
          </span>
          <div>
            <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {t('social.block_confirm_title', { name: displayName })}
            </h2>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              {t('social.block_confirm_subtitle')}
            </p>
          </div>
        </div>

        <ul className="space-y-1.5 rounded-xl border border-slate-200/80 bg-slate-50 p-3 text-xs leading-relaxed text-slate-600 dark:border-slate-800 dark:bg-[#1A2234] dark:text-slate-300">
          <li>• {t('social.block_effect_relations')}</li>
          <li>• {t('social.block_effect_visibility')}</li>
          <li>• {t('social.block_effect_messaging')}</li>
          <li>• {t('social.block_effect_unblock')}</li>
        </ul>

        <div className="mt-5 flex justify-end gap-2">
          <Button type="button" variant="outline" size="sm" onClick={onCancel} disabled={isBlocking}>
            {t('common.cancel')}
          </Button>
          <Button type="button" variant="danger" size="sm" onClick={onConfirm} disabled={isBlocking}>
            {isBlocking ? t('common.saving') : t('social.block_confirm_submit')}
          </Button>
        </div>
      </div>
    </div>
  )
}
