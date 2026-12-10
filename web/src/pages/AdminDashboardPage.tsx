import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Activity,
  FileText,
  Flag,
  MessageSquare,
  RefreshCw,
  ShieldAlert,
  Users,
} from 'lucide-react'
import { adminApi } from '../api/admin'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

/** Trang Dashboard quản trị: số liệu tổng quan và biểu đồ hoạt động theo ngày. */
export function AdminDashboardPage() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [days, setDays] = useState<7 | 14 | 30>(14)

  const dashboardQuery = useQuery({
    queryKey: ['admin', 'dashboard', days],
    queryFn: () => adminApi.getDashboard(days),
  })

  const rebuildMutation = useMutation({
    mutationFn: () => adminApi.rebuildStats(30),
    onSuccess: (res) => {
      toast.success(t('admin.dashboard_rebuilt', { count: res.updatedDays }))
      void queryClient.invalidateQueries({ queryKey: ['admin', 'dashboard'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  if (dashboardQuery.isLoading) {
    return (
      <div className="flex items-center justify-center gap-2 py-12 text-slate-500">
        <Spinner className="h-5 w-5" />
        {t('common.loading')}
      </div>
    )
  }

  if (dashboardQuery.isError || !dashboardQuery.data) {
    return (
      <Alert variant="error">
        <p className="mb-2 font-medium">{t('common.error_title')}</p>
        <p className="mb-3">
          {translateErrorCode(
            t,
            dashboardQuery.error instanceof ApiError ? dashboardQuery.error.code : 'INTERNAL_ERROR',
          )}
        </p>
        <Button variant="outline" size="sm" onClick={() => void dashboardQuery.refetch()}>
          {t('common.retry')}
        </Button>
      </Alert>
    )
  }

  const { overview, dailyStats } = dashboardQuery.data
  const maxDailyTotal = Math.max(
    1,
    ...dailyStats.map(
      (d) => d.newUsers + d.newPosts + d.newComments + d.newMessages + d.callsCount + d.reportsCount,
    ),
  )

  const locale = i18n.language === 'vi' ? 'vi-VN' : 'en-US'

  const kpis = [
    {
      label: t('admin.kpi_users'),
      value: overview.totalUsers,
      sub: t('admin.kpi_users_sub', {
        active: overview.activeUsers,
        locked: overview.lockedUsers,
      }),
      icon: Users,
      accent: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300',
      to: '/admin/users',
    },
    {
      label: t('admin.kpi_posts'),
      value: overview.totalPosts,
      sub: t('admin.kpi_hidden_sub', { hidden: overview.hiddenPosts }),
      icon: FileText,
      accent: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300',
      to: '/admin/content',
    },
    {
      label: t('admin.kpi_comments'),
      value: overview.totalComments,
      sub: t('admin.kpi_hidden_sub', { hidden: overview.hiddenComments }),
      icon: MessageSquare,
      accent: 'bg-cyan-50 text-cyan-600 dark:bg-cyan-500/15 dark:text-cyan-300',
      to: '/admin/content',
    },
    {
      label: t('admin.kpi_pending_reports'),
      value: overview.pendingReports,
      sub: t('admin.kpi_pending_reports_sub'),
      icon: Flag,
      accent:
        overview.pendingReports > 0
          ? 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300'
          : 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300',
      to: '/admin/reports',
    },
    {
      label: t('admin.kpi_realtime'),
      value: overview.totalMessages + overview.totalCalls,
      sub: t('admin.kpi_realtime_sub', {
        messages: overview.totalMessages,
        calls: overview.totalCalls,
      }),
      icon: Activity,
      accent: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300',
      to: '/admin/audit-logs',
    },
    {
      label: t('admin.kpi_keywords'),
      value: overview.activeKeywords,
      sub: t('admin.kpi_keywords_sub'),
      icon: ShieldAlert,
      accent: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
      to: '/admin/moderation',
    },
  ]

  return (
    <div className="space-y-5">
      {/* Bộ lọc ngày & nút đồng bộ */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="inline-flex rounded-xl border border-slate-200 bg-white p-1 dark:border-slate-800 dark:bg-[#121826]">
          {([7, 14, 30] as const).map((option) => (
            <button
              key={option}
              type="button"
              onClick={() => setDays(option)}
              className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors ${
                days === option
                  ? 'bg-sky-500 text-white'
                  : 'text-slate-600 hover:text-slate-900 dark:text-slate-300 dark:hover:text-slate-100'
              }`}
            >
              {t('admin.days_range', { count: option })}
            </button>
          ))}
        </div>

        <Button
          size="sm"
          variant="outline"
          disabled={rebuildMutation.isPending}
          onClick={() => rebuildMutation.mutate()}
        >
          <RefreshCw className={`h-3.5 w-3.5 ${rebuildMutation.isPending ? 'animate-spin' : ''}`} />
          {rebuildMutation.isPending ? t('common.saving') : t('admin.rebuild_stats')}
        </Button>
      </div>

      {/* Thẻ KPI tổng quan */}
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {kpis.map((item) => {
          const Icon = item.icon
          return (
            <Link key={item.label} to={item.to} className="block transition-transform hover:-translate-y-0.5">
              <Card className="h-full p-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <p className="text-xs font-medium text-slate-500 dark:text-slate-400">
                      {item.label}
                    </p>
                    <p className="mt-1.5 text-2xl font-bold tabular-nums text-slate-900 dark:text-slate-100">
                      {item.value.toLocaleString(locale)}
                    </p>
                    <p className="mt-1 truncate text-xs text-slate-500 dark:text-slate-400">
                      {item.sub}
                    </p>
                  </div>
                  <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${item.accent}`}>
                    <Icon className="h-5 w-5" />
                  </span>
                </div>
              </Card>
            </Link>
          )
        })}
      </div>

      {/* Biểu đồ cột hoạt động theo ngày */}
      <Card className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">
              {t('admin.daily_chart_title')}
            </h2>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              {t('admin.daily_chart_subtitle')}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-3 text-xs text-slate-600 dark:text-slate-300">
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2.5 w-2.5 rounded-xs bg-sky-500" />
              {t('admin.metric_posts_comments')}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2.5 w-2.5 rounded-xs bg-emerald-500" />
              {t('admin.metric_messages_calls')}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2.5 w-2.5 rounded-xs bg-rose-500" />
              {t('admin.metric_reports')}
            </span>
          </div>
        </div>

        <div className="overflow-x-auto pb-2">
          <div className="flex h-44 min-w-[520px] items-end gap-1.5 border-b border-slate-200 px-1 pt-4 dark:border-slate-800">
            {dailyStats.map((day) => {
              const social = day.newPosts + day.newComments + day.newUsers
              const realtime = day.newMessages + day.callsCount
              const reports = day.reportsCount
              const total = social + realtime + reports
              const heightPct = total === 0 ? 3 : Math.max(8, Math.round((total / maxDailyTotal) * 100))
              const dateLabel = new Date(`${day.statDate}T00:00:00Z`).toLocaleDateString(locale, {
                day: '2-digit',
                month: '2-digit',
              })

              const socialPct = total > 0 ? (social / total) * 100 : 0
              const realtimePct = total > 0 ? (realtime / total) * 100 : 0
              const reportsPct = total > 0 ? Math.max(0, 100 - socialPct - realtimePct) : 0

              const tooltip = `${dateLabel}: ${day.newUsers} ${t('admin.col_new_users')}, ${day.newPosts} ${t('admin.col_posts')}, ${day.newComments} ${t('admin.col_comments')}, ${day.newMessages} ${t('admin.col_messages')}, ${day.callsCount} ${t('admin.col_calls')}, ${day.reportsCount} ${t('admin.col_reports')}`

              return (
                <div
                  key={day.statDate}
                  title={tooltip}
                  className="group flex flex-1 flex-col items-center gap-1.5"
                >
                  <div className="flex h-32 w-full items-end justify-center">
                    <div
                      className="flex w-full max-w-[26px] flex-col-reverse overflow-hidden rounded-t-md bg-slate-200 transition-opacity group-hover:opacity-85 dark:bg-slate-800"
                      style={{ height: `${heightPct}%` }}
                    >
                      {total > 0 && (
                        <>
                          <div className="bg-sky-500" style={{ height: `${socialPct}%` }} />
                          <div className="bg-emerald-500" style={{ height: `${realtimePct}%` }} />
                          <div className="bg-rose-500" style={{ height: `${reportsPct}%` }} />
                        </>
                      )}
                    </div>
                  </div>
                  <span className="whitespace-nowrap text-[11px] tabular-nums text-slate-500 dark:text-slate-400">
                    {dateLabel}
                  </span>
                </div>
              )
            })}
          </div>
        </div>
      </Card>

      {/* Bảng chi tiết theo ngày */}
      <Card className="overflow-hidden p-0">
        <div className="overflow-x-auto">
          <table className="w-full text-xs">
            <thead className="bg-slate-50 text-left uppercase tracking-wide text-slate-500 dark:bg-slate-950/60">
              <tr>
                <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.col_date')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_new_users')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_active_users')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_posts')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_comments')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_messages')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_calls')}</th>
                <th className="whitespace-nowrap px-4 py-3 font-semibold text-right">{t('admin.col_reports')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
              {[...dailyStats].reverse().map((day) => (
                <tr key={day.statDate} className="hover:bg-slate-50 dark:hover:bg-slate-800/40">
                  <td className="whitespace-nowrap px-4 py-2.5 font-medium tabular-nums">
                    {new Date(`${day.statDate}T00:00:00Z`).toLocaleDateString(locale)}
                  </td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.newUsers}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.activeUsers}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.newPosts}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.newComments}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.newMessages}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.callsCount}</td>
                  <td className="whitespace-nowrap px-4 py-2.5 text-right tabular-nums">{day.reportsCount}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  )
}
