import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Plus, Search, ShieldAlert, Trash2 } from 'lucide-react'
import { adminApi } from '../api/admin'
import type { KeywordAction } from '../api/types'
import { ApiError } from '../lib/http'
import { translateErrorCode } from '../lib/errorMessages'
import { toast } from '../stores/toastStore'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { Alert, Card, Spinner } from '../components/ui/Feedback'

/** Trang công cụ kiểm duyệt nâng cao: quản lý từ khóa cấm (`Flag` / `Block`). */
export function AdminModerationPage() {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [action, setAction] = useState<KeywordAction>('Flag')
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')

  const keywordsQuery = useQuery({
    queryKey: ['admin', 'keywords', search],
    queryFn: () => adminApi.listKeywords(search || undefined),
  })

  const createMutation = useMutation({
    mutationFn: () => adminApi.createKeyword({ keyword: keyword.trim(), action }),
    onSuccess: () => {
      setKeyword('')
      toast.success(t('admin.keyword_added'))
      void queryClient.invalidateQueries({ queryKey: ['admin', 'keywords'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'audit-logs'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => adminApi.deleteKeyword(id),
    onSuccess: () => {
      toast.success(t('admin.keyword_deleted'))
      void queryClient.invalidateQueries({ queryKey: ['admin', 'keywords'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'dashboard'] })
      void queryClient.invalidateQueries({ queryKey: ['admin', 'audit-logs'] })
    },
    onError: (err) => {
      const code = err instanceof ApiError ? err.code : 'INTERNAL_ERROR'
      toast.error(translateErrorCode(t, code))
    },
  })

  const keywords = keywordsQuery.data ?? []
  const locale = i18n.language === 'vi' ? 'vi-VN' : 'en-US'

  return (
    <div className="space-y-5">
      {/* Giải thích cơ chế kiểm duyệt tự động */}
      <Card className="border-sky-200/80 bg-sky-50/50 p-4 dark:border-sky-500/20 dark:bg-sky-500/10">
        <div className="flex items-start gap-3">
          <ShieldAlert className="mt-0.5 h-5 w-5 shrink-0 text-sky-600 dark:text-sky-400" />
          <div className="space-y-1 text-xs text-slate-600 dark:text-slate-300">
            <p className="font-bold text-slate-900 dark:text-slate-100">
              {t('admin.moderation_guide_title')}
            </p>
            <p>{t('admin.moderation_guide_desc')}</p>
          </div>
        </div>
      </Card>

      {/* Form thêm từ khóa mới */}
      <Card className="p-4">
        <form
          className="flex flex-wrap items-center gap-2"
          onSubmit={(e) => {
            e.preventDefault()
            if (keyword.trim()) {
              createMutation.mutate()
            }
          }}
        >
          <div className="min-w-[200px] flex-1">
            <Input
              value={keyword}
              onChange={(e) => setKeyword(e.target.value)}
              maxLength={100}
              placeholder={t('admin.keyword_input_placeholder')}
              aria-label={t('admin.keyword_input_placeholder')}
            />
          </div>
          <select
            value={action}
            onChange={(e) => setAction(e.target.value as KeywordAction)}
            aria-label={t('admin.keyword_action')}
            className="h-10 rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-700 dark:border-slate-700 dark:bg-[#1A2234] dark:text-slate-200"
          >
            <option value="Flag">{t('admin.keyword_action_flag')}</option>
            <option value="Block">{t('admin.keyword_action_block')}</option>
          </select>
          <Button
            type="submit"
            disabled={createMutation.isPending || keyword.trim().length === 0}
            className="whitespace-nowrap"
          >
            <Plus className="h-4 w-4" />
            {createMutation.isPending ? t('common.saving') : t('admin.keyword_add_btn')}
          </Button>
        </form>
      </Card>

      {/* Tìm kiếm danh sách từ khóa */}
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          setSearch(searchInput.trim())
        }}
      >
        <Input
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          placeholder={t('admin.keyword_search_placeholder')}
          aria-label={t('common.search')}
        />
        <Button type="submit" variant="outline" className="shrink-0 whitespace-nowrap">
          <Search className="h-4 w-4" />
          {t('common.search')}
        </Button>
      </form>

      {keywordsQuery.isLoading && (
        <div className="flex items-center justify-center gap-2 py-10 text-slate-500">
          <Spinner className="h-5 w-5" />
          {t('common.loading')}
        </div>
      )}

      {keywordsQuery.isError && (
        <Alert variant="error">
          <p className="mb-2 font-medium">{t('common.error_title')}</p>
          <Button variant="outline" size="sm" onClick={() => void keywordsQuery.refetch()}>
            {t('common.retry')}
          </Button>
        </Alert>
      )}

      {!keywordsQuery.isLoading && !keywordsQuery.isError && keywords.length === 0 && (
        <Card className="py-10 text-center text-sm text-slate-500">{t('admin.keyword_empty')}</Card>
      )}

      {keywords.length > 0 && (
        <Card className="overflow-hidden p-0">
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="bg-slate-50 text-left text-xs uppercase tracking-wide text-slate-500 dark:bg-slate-950/60">
                <tr>
                  <th className="px-4 py-3 font-semibold">{t('admin.keyword_col')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.keyword_action')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.keyword_creator')}</th>
                  <th className="whitespace-nowrap px-4 py-3 font-semibold">{t('admin.created_at')}</th>
                  <th className="whitespace-nowrap px-4 py-3 text-right font-semibold">{t('admin.actions')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 dark:divide-slate-800">
                {keywords.map((item) => (
                  <tr key={item.id} className="hover:bg-slate-50 dark:hover:bg-slate-800/40">
                    <td className="px-4 py-3 font-mono text-sm font-semibold text-slate-900 dark:text-slate-100">
                      {item.keyword}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <span
                        className={`inline-flex items-center whitespace-nowrap rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                          item.action === 'Block'
                            ? 'bg-rose-50 text-rose-700 dark:bg-rose-950/60 dark:text-rose-300'
                            : 'bg-amber-50 text-amber-700 dark:bg-amber-950/60 dark:text-amber-300'
                        }`}
                      >
                        {item.action === 'Block'
                          ? t('admin.keyword_action_block')
                          : t('admin.keyword_action_flag')}
                      </span>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-xs text-slate-500">
                      {item.creator ? `@${item.creator.userName}` : '—'}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-xs tabular-nums text-slate-500">
                      {new Date(item.createdAt).toLocaleDateString(locale)}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-right">
                      <Button
                        size="sm"
                        variant="ghost"
                        disabled={deleteMutation.isPending}
                        onClick={() => deleteMutation.mutate(item.id)}
                      >
                        <Trash2 className="h-4 w-4 text-rose-500" />
                        <span>{t('admin.delete_btn')}</span>
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}
    </div>
  )
}
