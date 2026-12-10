import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useInfiniteQuery } from '@tanstack/react-query'
import { Lock, Search, Unlock, Users } from 'lucide-react'
import { adminApi } from '../api/admin'
import type { AdminUserSummary } from '../api/types'
import { AccountStatusDialog } from '../components/admin/AccountStatusDialog'
import { useAuthStore } from '../stores/authStore'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

const PAGE_SIZE = 10

/**
 * Trang quản trị tài khoản: tìm kiếm, phân trang con trỏ, khóa/mở khóa (GĐ 5).
 * Gộp tên hiển thị + @username và cắt ngắn email dài có tooltip để bảng không tràn ngang,
 * giữ badge trạng thái và nút thao tác luôn nằm trên 1 dòng.
 */
export function AdminUsersPage() {
  const { t, i18n } = useTranslation()
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [dialogUser, setDialogUser] = useState<AdminUserSummary | null>(null)
  const currentUserId = useAuthStore((state) => state.user?.id)

  const {
    data,
    isLoading,
    isError,
    error,
    refetch,
    fetchNextPage,
    hasNextPage,
    isFetchingNextPage,
  } = useInfiniteQuery({
    queryKey: ['admin', 'users', search],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }: { pageParam: string | undefined }) =>
      adminApi.listUsers({ cursor: pageParam, limit: PAGE_SIZE, search: search || undefined }),
    getNextPageParam: (lastPage) => (lastPage.hasMore ? (lastPage.nextCursor ?? undefined) : undefined),
  })

  const users = data?.pages.flatMap((page) => page.items) ?? []
  const activeCount = users.filter((item) => item.accountStatus === 'Active').length
  const lockedCount = users.filter((item) => item.accountStatus === 'Locked').length

  const statusLabel = (status: string) =>
    ({
      Active: t('admin.status_active'),
      Locked: t('admin.status_locked'),
      Deleted: t('admin.status_deleted'),
    })[status] ?? status

  const statusClass = (status: string) =>
    status === 'Active'
      ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/60 dark:text-emerald-300'
      : 'bg-rose-50 text-rose-700 dark:bg-rose-950/60 dark:text-rose-300'

  return (
    <div className="space-y-5">
      {!isLoading && !isError && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <Card className="p-4">
            <p className="text-xs text-slate-500 dark:text-slate-400">{t('admin.stat_shown')}</p>
            <p className="mt-1 text-2xl font-bold tabular-nums text-slate-900 dark:text-slate-100">
              {users.length}
            </p>
          </Card>
          <Card className="p-4">
            <p className="text-xs text-slate-500 dark:text-slate-400">{t('admin.stat_active')}</p>
            <p className="mt-1 text-2xl font-bold tabular-nums text-emerald-600 dark:text-emerald-400">
              {activeCount}
            </p>
          </Card>
          <Card className="p-4">
            <p className="text-xs text-slate-500 dark:text-slate-400">{t('admin.stat_locked')}</p>
            <p className="mt-1 text-2xl font-bold tabular-nums text-rose-600 dark:text-rose-400">
              {lockedCount}
            </p>
          </Card>
        </div>
      )}

      <form
        className="flex gap-2"
        onSubmit={(event) => {
          event.preventDefault()
          setSearch(searchInput.trim())
        }}
      >
        <Input
          value={searchInput}
          onChange={(event) => setSearchInput(event.target.value)}
          placeholder={t('admin.search_placeholder')}
          aria-label={t('common.search')}
        />
        <Button type="submit" variant="outline" className="shrink-0 whitespace-nowrap">
          <Search className="h-4 w-4" />
          {t('common.search')}
        </Button>
      </form>

      {isLoading && (
        <div className="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Spinner className="h-5 w-5" />
          {t('common.loading')}
        </div>
      )}

      {isError && (
        <Alert variant="error">
          <p className="mb-2 font-medium">{t('common.error_title')}</p>
          <p className="mb-3">
            {translateErrorCode(t, error instanceof ApiError ? error.code : 'INTERNAL_ERROR')}
          </p>
          <Button variant="outline" size="sm" onClick={() => void refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      )}

      {!isLoading && !isError && users.length === 0 && (
        <Card className="flex flex-col items-center gap-2 py-12 text-center text-slate-500">
          <Users className="h-8 w-8 text-slate-300" />
          <p>{t('admin.empty')}</p>
        </Card>
      )}

      {users.length > 0 && (
        <Card className="overflow-hidden p-0">
          <div className="overflow-x-auto">
            <table className="w-full min-w-[720px] table-fixed text-sm">
              <colgroup>
                <col className="w-[26%]" />
                <col className="w-[28%]" />
                <col className="w-[18%]" />
                <col className="w-[14%]" />
                <col className="w-[14%]" />
              </colgroup>
              <thead className="bg-slate-50 text-left text-xs uppercase tracking-wide text-slate-500 dark:bg-slate-950/60">
                <tr>
                  <th className="px-4 py-3 font-semibold">{t('admin.user')}</th>
                  <th className="px-4 py-3 font-semibold">{t('admin.email')}</th>
                  <th className="px-4 py-3 font-semibold whitespace-nowrap">{t('admin.status')}</th>
                  <th className="px-4 py-3 font-semibold whitespace-nowrap">{t('admin.created_at')}</th>
                  <th className="px-4 py-3 text-right font-semibold whitespace-nowrap">{t('admin.actions')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {users.map((user) => (
                  <tr key={user.id} className="hover:bg-slate-50 dark:hover:bg-slate-800/40">
                    <td className="px-4 py-3 align-middle">
                      <p
                        className="truncate font-semibold text-slate-900 dark:text-slate-100"
                        title={user.displayName}
                      >
                        {user.displayName}
                      </p>
                      <p
                        className="truncate text-xs text-slate-500 dark:text-slate-400"
                        title={`@${user.userName}`}
                      >
                        @{user.userName}
                      </p>
                    </td>
                    <td className="px-4 py-3 align-middle">
                      <p
                        className="truncate text-slate-600 dark:text-slate-300"
                        title={user.email}
                      >
                        {user.email}
                      </p>
                    </td>
                    <td className="px-4 py-3 align-middle">
                      <span
                        className={`inline-flex items-center whitespace-nowrap rounded-full px-2.5 py-0.5 text-xs font-medium ${statusClass(user.accountStatus)}`}
                      >
                        {statusLabel(user.accountStatus)}
                      </span>
                      {/* Lý do khóa chỉ admin thấy (hợp đồng API mục 4). */}
                      {user.accountStatus === 'Locked' && user.lockedReason && (
                        <p className="mt-1 truncate text-xs text-slate-500" title={user.lockedReason}>
                          {user.lockedReason}
                        </p>
                      )}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 align-middle text-xs tabular-nums text-slate-500 dark:text-slate-400">
                      {new Date(user.createdAt).toLocaleDateString(
                        i18n.language === 'vi' ? 'vi-VN' : 'en-US',
                      )}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-right align-middle">
                      {user.id === currentUserId ? (
                        <span className="text-xs text-slate-400" title={t('admin.cannot_lock_self')}>
                          {t('admin.you')}
                        </span>
                      ) : user.accountStatus === 'Locked' ? (
                        <Button
                          size="sm"
                          variant="outline"
                          className="whitespace-nowrap"
                          onClick={() => setDialogUser(user)}
                        >
                          <Unlock className="h-3.5 w-3.5" />
                          {t('admin.unlock')}
                        </Button>
                      ) : (
                        <Button
                          size="sm"
                          variant="danger"
                          className="whitespace-nowrap"
                          onClick={() => setDialogUser(user)}
                        >
                          <Lock className="h-3.5 w-3.5" />
                          {t('admin.lock')}
                        </Button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      {users.length > 0 && (
        <div className="flex flex-col items-center gap-3">
          <p className="text-xs text-slate-500">{t('admin.total_shown', { count: users.length })}</p>
          {hasNextPage && (
            <Button
              variant="outline"
              onClick={() => void fetchNextPage()}
              disabled={isFetchingNextPage}
            >
              {isFetchingNextPage ? (
                <>
                  <Spinner />
                  {t('admin.loading_more')}
                </>
              ) : (
                t('admin.load_more')
              )}
            </Button>
          )}
        </div>
      )}

      {dialogUser && (
        <AccountStatusDialog user={dialogUser} onClose={() => setDialogUser(null)} />
      )}
    </div>
  )
}
