import type { ConversationCategory } from '../api/conversations'

export interface ConversationCategoryMeta {
  id: ConversationCategory
  labelKey: string
  dotClass: string
  iconColorClass: string
  badgeClass: string
  chipActiveClass: string
}

/** Danh sách 5 thẻ màu phân loại hội thoại (khớp `ConversationRules.AllowedCategories` ở backend). */
export const CONVERSATION_CATEGORIES: ConversationCategoryMeta[] = [
  {
    id: 'CloseFriends',
    labelKey: 'chat.categories.CloseFriends',
    dotClass: 'bg-rose-500',
    iconColorClass: 'text-rose-500',
    badgeClass:
      'bg-rose-500/12 text-rose-700 ring-1 ring-rose-500/25 dark:bg-rose-500/20 dark:text-rose-300',
    chipActiveClass:
      'bg-rose-600 text-white border-rose-600 dark:bg-rose-500 dark:border-rose-500',
  },
  {
    id: 'Work',
    labelKey: 'chat.categories.Work',
    dotClass: 'bg-sky-500',
    iconColorClass: 'text-sky-500',
    badgeClass:
      'bg-sky-500/12 text-sky-700 ring-1 ring-sky-500/25 dark:bg-sky-500/20 dark:text-sky-300',
    chipActiveClass: 'bg-sky-600 text-white border-sky-600 dark:bg-sky-500 dark:border-sky-500',
  },
  {
    id: 'Family',
    labelKey: 'chat.categories.Family',
    dotClass: 'bg-emerald-500',
    iconColorClass: 'text-emerald-500',
    badgeClass:
      'bg-emerald-500/12 text-emerald-700 ring-1 ring-emerald-500/25 dark:bg-emerald-500/20 dark:text-emerald-300',
    chipActiveClass:
      'bg-emerald-600 text-white border-emerald-600 dark:bg-emerald-500 dark:border-emerald-500',
  },
  {
    id: 'Study',
    labelKey: 'chat.categories.Study',
    dotClass: 'bg-violet-500',
    iconColorClass: 'text-violet-500',
    badgeClass:
      'bg-violet-500/12 text-violet-700 ring-1 ring-violet-500/25 dark:bg-violet-500/20 dark:text-violet-300',
    chipActiveClass:
      'bg-violet-600 text-white border-violet-600 dark:bg-violet-500 dark:border-violet-500',
  },
  {
    id: 'Important',
    labelKey: 'chat.categories.Important',
    dotClass: 'bg-amber-500',
    iconColorClass: 'text-amber-500',
    badgeClass:
      'bg-amber-500/15 text-amber-800 ring-1 ring-amber-500/30 dark:bg-amber-500/20 dark:text-amber-300',
    chipActiveClass:
      'bg-amber-500 text-white border-amber-500 dark:bg-amber-500 dark:border-amber-500',
  },
]

const CATEGORY_MAP = new Map<ConversationCategory, ConversationCategoryMeta>(
  CONVERSATION_CATEGORIES.map((item) => [item.id, item]),
)

export function getCategoryMeta(
  category: ConversationCategory | null | undefined,
): ConversationCategoryMeta | null {
  return category ? (CATEGORY_MAP.get(category) ?? null) : null
}
