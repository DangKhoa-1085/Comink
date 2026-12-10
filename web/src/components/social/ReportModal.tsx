import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation } from '@tanstack/react-query'
import { Flag } from 'lucide-react'
import { reportsApi } from '../../api/reports'
import type { ReportReason, ReportTargetType } from '../../api/types'
import { ApiError } from '../../lib/http'
import { translateErrorCode } from '../../lib/errorMessages'
import { toast } from '../../stores/toastStore'
import { Button } from '../ui/Button'

interface ReportModalProps {
  targetType: ReportTargetType
  targetId: string
  targetLabel?: string
  onClose: () => void
}

const REASONS: ReportReason[] = ['Spam', 'Harassment', 'Inappropriate', 'Misinformation', 'Other']

/** Hộp thoại để người dùng gửi báo cáo vi phạm cho bài viết, bình luận hoặc tài khoản. */
export function ReportModal({ targetType, targetId, targetLabel, onClose }: ReportModalProps) {
  const { t } = useTranslation()
  const [reason, setReason] = useState<ReportReason>('Inappropriate')
  const [description, setDescription] = useState('')

  const reportMutation = useMutation({
    mutationFn: () =>
      reportsApi.create({
        targetType,
        targetId,
        reason,
        description,
      }),
    onSuccess: () => {
      toast.success(t('report.submitted_success'))
      onClose()
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  return (
    <div
      role="dialog"
      aria-modal="true"
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4 backdrop-blur-xs"
    >
      <div className="w-full max-w-md space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
        <div className="flex items-center gap-2.5">
          <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-400">
            <Flag className="h-4 w-4" />
          </span>
          <div>
            <h3 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {t('report.modal_title')}
            </h3>
            {targetLabel && (
              <p className="line-clamp-1 text-xs text-slate-500 dark:text-slate-400">{targetLabel}</p>
            )}
          </div>
        </div>

        <div>
          <p className="mb-2 text-xs font-semibold text-slate-700 dark:text-slate-300">
            {t('report.reason_label')}
          </p>
          <div className="space-y-1.5">
            {REASONS.map((item) => (
              <label
                key={item}
                className={`flex cursor-pointer items-center gap-2.5 rounded-xl border px-3 py-2 text-xs font-medium transition-colors ${
                  reason === item
                    ? 'border-sky-400 bg-sky-50/70 text-sky-700 dark:border-sky-500 dark:bg-sky-500/15 dark:text-sky-300'
                    : 'border-slate-200 text-slate-700 hover:bg-slate-50 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800/50'
                }`}
              >
                <input
                  type="radio"
                  name="reportReason"
                  value={item}
                  checked={reason === item}
                  onChange={() => setReason(item)}
                  className="text-sky-600"
                />
                <span>{t(`report.reason_${item.toLowerCase()}`)}</span>
              </label>
            ))}
          </div>
        </div>

        <div>
          <label
            htmlFor="reportDescription"
            className="mb-1.5 block text-xs font-semibold text-slate-700 dark:text-slate-300"
          >
            {t('report.description_label')}
          </label>
          <textarea
            id="reportDescription"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            rows={3}
            maxLength={1000}
            placeholder={t('report.description_placeholder')}
            className="w-full resize-none rounded-xl border border-slate-200 bg-white p-3 text-sm outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
          />
        </div>

        <div className="flex justify-end gap-2">
          <Button variant="outline" size="sm" onClick={onClose}>
            {t('common.cancel')}
          </Button>
          <Button
            size="sm"
            variant="danger"
            disabled={reportMutation.isPending}
            onClick={() => reportMutation.mutate()}
          >
            {reportMutation.isPending ? t('common.saving') : t('report.submit_btn')}
          </Button>
        </div>
      </div>
    </div>
  )
}
