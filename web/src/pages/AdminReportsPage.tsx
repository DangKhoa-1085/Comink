import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, Flag, XCircle } from 'lucide-react'
import { adminApi } from '../api/admin'
import type {
  AdminReportItem,
  ReportContentAction,
  ReportResolutionDecision,
  ReportStatus,
  ReportTargetType,
} from '../api/types'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

/** Trang xử lý hàng đợi báo cáo vi phạm cho quản trị viên. */
export function AdminReportsPage() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [statusFilter, setStatusFilter] = useState<ReportStatus | ''>('Pending')
  const [typeFilter, setTypeFilter] = useState<ReportTargetType | ''>('')
  const [selectedReport, setSelectedReport] = useState<AdminReportItem | null>(null)
  const [decision, setDecision] = useState<ReportResolutionDecision>('Resolve')
  const [contentAction, setContentAction] = useState<ReportContentAction>('None')
  const [note, setNote] = useState('')

  const reportsQuery = useInfiniteQuery({
    queryKey: ['admin', 'reports', statusFilter, typeFilter],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) =>
      adminApi.listReports({
        status: statusFilter,
        targetType: typeFilter,
        cursor: pageParam,
        limit: 15,
      }),
    getNextPageParam: (last) => (last.hasMore ? (last.nextCursor ?? undefined) : undefined),
  })

  const handleMutation = useMutation({
    mutationFn: () =>
      adminApi.handleReport(selectedReport!.id, {
        decision,
        contentAction: decision === 'Dismiss' ? 'None' : contentAction,
        note,
      }),
    onSuccess: () => {
      toast.success(t('admin.report_handled_success'))
      setSelectedReport(null)
      setNote('')
      setContentAction('None')
      void queryClient.invalidateQueries({ queryKey: ['admin', 'reports'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'posts'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'comments'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'audit-logs'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const reports = reportsQuery.data?.pages.flatMap((p) => p.items) ?? []
  const locale = i18n.language === 'vi' ? 'vi-VN' : 'en-US'

  const statusBadge = (status: ReportStatus) => {
    const map: Record<ReportStatus, string> = {
      Pending: 'bg-amber-50 text-amber-700 dark:bg-amber-950/60 dark:text-amber-300',
      Resolved: 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300',
      Dismissed: 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300',
    }
    return (
      <span className={`inline-flex items-center whitespace-nowrap rounded-full px-2.5 py-0.5 text-xs font-medium ${map[status]}`}>
        {t(`admin.report_status_${status.toLowerCase()}`)}
      </span>
    )
  }

  const openModal = (report: AdminReportItem, initialDecision: ReportResolutionDecision) => {
    setSelectedReport(report)
    setDecision(initialDecision)
    setContentAction(
      initialDecision === 'Resolve' && (report.targetType === 'Post' || report.targetType === 'Comment')
        ? 'HideContent'
        : 'None',
    )
    setNote('')
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <select
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value as ReportStatus | '')}
          aria-label={t('admin.status')}
          className="h-9 rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-700 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-200"
        >
          <option value="">{t('admin.filter_all_status')}</option>
          <option value="Pending">{t('admin.report_status_pending')}</option>
          <option value="Resolved">{t('admin.report_status_resolved')}</option>
          <option value="Dismissed">{t('admin.report_status_dismissed')}</option>
        </select>

        <select
          value={typeFilter}
          onChange={(e) => setTypeFilter(e.target.value as ReportTargetType | '')}
          aria-label={t('admin.report_target_type')}
          className="h-9 rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-700 dark:border-slate-700 dark:bg-[#121826] dark:text-slate-200"
        >
          <option value="">{t('admin.report_all_targets')}</option>
          <option value="Post">{t('report.target_post')}</option>
          <option value="Comment">{t('report.target_comment')}</option>
          <option value="Message">{t('report.target_message')}</option>
          <option value="User">{t('report.target_user')}</option>
        </select>
      </div>

      {reportsQuery.isLoading && (
        <div className="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Spinner className="h-5 w-5" />
          {t('common.loading')}
        </div>
      )}

      {reportsQuery.isError && (
        <Alert variant="error">
          <p className="mb-2 font-medium">{t('common.error_title')}</p>
          <Button variant="outline" size="sm" onClick={() => void reportsQuery.refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      )}

      {!reportsQuery.isLoading && !reportsQuery.isError && reports.length === 0 && (
        <Card className="flex flex-col items-center gap-2 py-12 text-center text-slate-500">
          <Flag className="h-8 w-8 text-slate-300" />
          <p className="text-sm">{t('admin.reports_empty')}</p>
        </Card>
      )}

      {reports.length > 0 && (
        <div className="space-y-3">
          {reports.map((report) => (
            <Card key={report.id} className="space-y-3 p-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="inline-flex items-center whitespace-nowrap rounded-full bg-sky-50 px-2.5 py-0.5 text-xs font-semibold text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
                      {t(`report.target_${report.targetType.toLowerCase()}`)}
                    </span>
                    <span className="inline-flex items-center whitespace-nowrap rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-semibold text-slate-700 dark:bg-slate-800 dark:text-slate-200">
                      {t(`report.reason_${report.reason.toLowerCase()}`)}
                    </span>
                    {statusBadge(report.status)}
                  </div>
                  <p className="text-xs text-slate-500 dark:text-slate-400">
                    {t('admin.reported_by')}:{' '}
                    <span className="font-semibold text-slate-700 dark:text-slate-200">
                      {report.reporter.displayName} (@{report.reporter.userName})
                    </span>
                    {report.targetOwner && (
                      <>
                        {' · '}
                        {t('admin.target_owner')}:{' '}
                        <span className="font-semibold text-slate-700 dark:text-slate-200">
                          {report.targetOwner.displayName} (@{report.targetOwner.userName})
                        </span>
                      </>
                    )}
                    {' · '}
                    <span className="tabular-nums">{new Date(report.createdAt).toLocaleString(locale)}</span>
                  </p>
                </div>

                {report.status === 'Pending' && (
                  <div className="flex shrink-0 flex-wrap items-center gap-2">
                    <Button size="sm" onClick={() => openModal(report, 'Resolve')}>
                      <CheckCircle2 className="h-3.5 w-3.5" />
                      {t('admin.resolve_btn')}
                    </Button>
                    <Button size="sm" variant="outline" onClick={() => openModal(report, 'Dismiss')}>
                      <XCircle className="h-3.5 w-3.5" />
                      {t('admin.dismiss_btn')}
                    </Button>
                  </div>
                )}
              </div>

              {report.targetPreview && (
                <div className="rounded-xl bg-slate-50 p-3 text-xs text-slate-700 dark:bg-[#1A2234] dark:text-slate-200">
                  <span className="font-semibold text-slate-500 dark:text-slate-400">
                    {t('admin.target_preview')}:{' '}
                  </span>
                  <span>{report.targetPreview}</span>
                  {report.targetStatus && (
                    <span className="ml-2 text-slate-400">({report.targetStatus})</span>
                  )}
                </div>
              )}

              {report.description && (
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  <span className="font-semibold">{t('admin.report_note')}: </span>
                  {report.description}
                </p>
              )}

              {report.status !== 'Pending' && report.handler && (
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  {t('admin.handled_by', {
                    name: `${report.handler.displayName} (@${report.handler.userName})`,
                  })}
                  {report.resolutionNote ? ` · ${report.resolutionNote}` : ''}
                </p>
              )}
            </Card>
          ))}
        </div>
      )}

      {reportsQuery.hasNextPage && (
        <div className="flex justify-center">
          <Button
            variant="outline"
            onClick={() => void reportsQuery.fetchNextPage()}
            disabled={reportsQuery.isFetchingNextPage}
          >
            {reportsQuery.isFetchingNextPage ? t('admin.loading_more') : t('admin.load_more')}
          </Button>
        </div>
      )}

      {/* Modal xử lý báo cáo */}
      {selectedReport && (
        <div
          role="dialog"
          aria-modal="true"
          className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4 backdrop-blur-xs"
        >
          <div className="w-full max-w-md space-y-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-xl dark:border-slate-800 dark:bg-[#121826]">
            <h3 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {decision === 'Resolve' ? t('admin.resolve_modal_title') : t('admin.dismiss_modal_title')}
            </h3>

            {decision === 'Resolve' && (
              <div>
                <label
                  htmlFor="contentActionSelect"
                  className="mb-1.5 block text-xs font-semibold text-slate-700 dark:text-slate-300"
                >
                  {t('admin.report_content_action_label')}
                </label>
                <select
                  id="contentActionSelect"
                  value={contentAction}
                  onChange={(e) => setContentAction(e.target.value as ReportContentAction)}
                  className="h-9 w-full rounded-xl border border-slate-200 bg-white px-3 text-sm dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
                >
                  <option value="None">{t('admin.action_none')}</option>
                  {(selectedReport.targetType === 'Post' || selectedReport.targetType === 'Comment') && (
                    <>
                      <option value="HideContent">{t('admin.action_hide_content')}</option>
                      <option value="DeleteContent">{t('admin.action_delete_content')}</option>
                    </>
                  )}
                  {selectedReport.targetOwner && (
                    <option value="LockUser">{t('admin.action_lock_user')}</option>
                  )}
                </select>
              </div>
            )}

            <div>
              <label
                htmlFor="resolutionNote"
                className="mb-1.5 block text-xs font-semibold text-slate-700 dark:text-slate-300"
              >
                {t('admin.resolution_note_label')}
              </label>
              <textarea
                id="resolutionNote"
                value={note}
                onChange={(e) => setNote(e.target.value)}
                rows={3}
                maxLength={1000}
                placeholder={t('admin.resolution_note_placeholder')}
                className="w-full resize-none rounded-xl border border-slate-200 bg-white p-3 text-sm outline-none focus:border-sky-400 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-100"
              />
            </div>

            <div className="flex justify-end gap-2">
              <Button variant="outline" size="sm" onClick={() => setSelectedReport(null)}>
                {t('common.cancel')}
              </Button>
              <Button
                size="sm"
                variant={decision === 'Dismiss' ? 'outline' : 'primary'}
                disabled={handleMutation.isPending}
                onClick={() => handleMutation.mutate()}
              >
                {handleMutation.isPending ? t('common.saving') : t('admin.confirm')}
              </Button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
