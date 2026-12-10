import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery } from '@tanstack/react-query'
import { History, Search } from 'lucide-react'
import { adminApi } from '../api/admin'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

/** Trang xem nhật ký quản trị (`audit_logs`, chỉ đọc). */
export function AdminAuditLogsPage() {
  const { t, i18n } = useTranslation()
  const [actionInput, setActionInput] = useState('')
  const [actionFilter, setActionFilter] = useState('')

  const logsQuery = useInfiniteQuery({
    queryKey: ['admin', 'audit-logs', actionFilter],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) =>
      adminApi.listAuditLogs({ action: actionFilter || undefined, cursor: pageParam, limit: 20 }),
    getNextPageParam: (last) => (last.hasMore ? (last.nextCursor ?? undefined) : undefined),
  })

  const logs = logsQuery.data?.pages.flatMap((p) => p.items) ?? []
  const locale = i18n.language === 'vi' ? 'vi-VN' : 'en-US'

  return (
    <div className="space-y-4">
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          setActionFilter(actionInput.trim())
        }}
      >
        <Input
          value={actionInput}
          onChange={(e) => setActionInput(e.target.value)}
          placeholder={t('admin.audit_search_placeholder')}
          aria-label={t('common.search')}
        />
        <Button type="submit" variant="outline" className="shrink-0 whitespace-nowrap">
          <Search className="h-4 w-4" />
          {t('common.search')}
        </Button>
      </form>

      {logsQuery.isLoading && (
        <div className="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Spinner className="h-5 w-5" />
          {t('common.loading')}
        </div>
      )}

      {logsQuery.isError && (
        <Alert variant="error">
          <p className="mb-2 font-medium">{t('common.error_title')}</p>
          <p className="mb-3">
            {translateErrorCode(
              t,
              logsQuery.error instanceof ApiError ? logsQuery.error.code : 'INTERNAL_ERROR',
            )}
          </p>
          <Button variant="outline" size="sm" onClick={() => void logsQuery.refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      )}

      {!logsQuery.isLoading && !logsQuery.isError && logs.length === 0 && (
        <Card className="flex flex-col items-center gap-2 py-12 text-center text-slate-500">
          <History className="h-8 w-8 text-slate-300" />
          <p className="text-sm">{t('admin.audit_empty')}</p>
        </Card>
      )}

      {logs.length > 0 && (
        <Card className="overflow-hidden p-0">
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead className="bg-slate-50 text-left uppercase tracking-wide text-slate-500 dark:bg-slate-950/60">
                <tr>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.audit_time')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.audit_admin')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.audit_action')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.audit_target')}</th>
                  <th className="px-4 py-3 font-semibold">{t('admin.audit_details')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.audit_ip')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {logs.map((log) => (
                  <tr key={log.id} className="hover:bg-slate-50 dark:hover:bg-slate-800/40">
                    <td className="whitespace-nowrap px-4 py-3 tabular-nums text-slate-500 dark:text-slate-400">
                      {new Date(log.createdAt).toLocaleString(locale)}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 font-medium text-slate-900 dark:text-slate-100">
                      @{log.admin.userName}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <span className="inline-flex items-center whitespace-nowrap rounded-full bg-sky-50 px-2.5 py-0.5 font-semibold text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
                        {log.action}
                      </span>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-slate-600 dark:text-slate-300">
                      {log.targetType ? `${log.targetType}` : '—'}
                      {log.targetId ? ` #${log.targetId.slice(0, 8)}` : ''}
                    </td>
                    <td className="max-w-xs truncate px-4 py-3 font-mono text-slate-500 dark:text-slate-400" title={log.details ?? undefined}>
                      {log.details || '—'}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 tabular-nums text-slate-500 dark:text-slate-400">
                      {log.ipAddress || '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      {logsQuery.hasNextPage && (
        <div className="flex justify-center">
          <Button
            variant="outline"
            onClick={() => void logsQuery.fetchNextPage()}
            disabled={logsQuery.isFetchingNextPage}
          >
            {logsQuery.isFetchingNextPage ? t('admin.loading_more') : t('admin.load_more')}
          </Button>
        </div>
      )}
    </div>
  )
}
