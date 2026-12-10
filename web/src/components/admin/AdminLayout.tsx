import { NavLink, Outlet } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import {
  BarChart3,
  FileText,
  Flag,
  History,
  ShieldAlert,
  ShieldCheck,
  Users,
} from 'lucide-react'
import { cn } from '../../lib/utils'

/** Khung điều hướng chung cho toàn bộ khu vực quản trị `/admin`. */
export function AdminLayout() {
  const { t } = useTranslation()

  const tabs = [
    { to: '/admin', label: t('admin.nav_dashboard'), icon: BarChart3, end: true },
    { to: '/admin/users', label: t('admin.nav_users'), icon: Users, end: false },
    { to: '/admin/content', label: t('admin.nav_content'), icon: FileText, end: false },
    { to: '/admin/reports', label: t('admin.nav_reports'), icon: Flag, end: false },
    { to: '/admin/audit-logs', label: t('admin.nav_audit_logs'), icon: History, end: false },
    { to: '/admin/moderation', label: t('admin.nav_moderation'), icon: ShieldAlert, end: false },
  ]

  return (
    <div className="mx-auto max-w-6xl space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300">
            <ShieldCheck className="h-5 w-5" />
          </span>
          <div>
            <h1 className="text-xl font-bold text-slate-900 dark:text-slate-100">
              {t('admin.hub_title')}
            </h1>
            <p className="text-xs text-slate-500 dark:text-slate-400">{t('admin.hub_subtitle')}</p>
          </div>
        </div>
      </div>

      {/* Thanh điều hướng tab quản trị, cuộn ngang gọn trên mobile */}
      <nav
        aria-label={t('admin.hub_title')}
        className="flex gap-1.5 overflow-x-auto rounded-2xl border border-slate-200/90 bg-white p-1.5 shadow-xs dark:border-slate-800 dark:bg-[#121826]"
      >
        {tabs.map((tab) => {
          const Icon = tab.icon
          return (
            <NavLink
              key={tab.to}
              to={tab.to}
              end={tab.end}
              className={({ isActive }) =>
                cn(
                  'inline-flex shrink-0 items-center gap-2 whitespace-nowrap rounded-xl px-3.5 py-2 text-xs font-semibold transition-colors',
                  isActive
                    ? 'bg-sky-500 text-white shadow-xs'
                    : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900 dark:text-slate-300 dark:hover:bg-slate-800/70 dark:hover:text-slate-100',
                )
              }
            >
              <Icon className="h-4 w-4 shrink-0" />
              <span>{tab.label}</span>
            </NavLink>
          )
        })}
      </nav>

      <Outlet />
    </div>
  )
}
