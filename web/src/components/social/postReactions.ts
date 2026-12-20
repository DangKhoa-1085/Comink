import type { PostReactionType } from '../../api/types'

export interface PostReactionMeta {
  type: PostReactionType
  emoji: string
  labelKey: string
  badgeBgClass: string
  textColorClass: string
  buttonActiveClass: string
}

/** Thứ tự và kiểu hiển thị chuẩn cho 6 loại cảm xúc trên bảng tin. */
export const POST_REACTIONS: PostReactionMeta[] = [
  {
    type: 'Like',
    emoji: '👍',
    labelKey: 'social.reaction_like',
    badgeBgClass: 'bg-sky-500',
    textColorClass: 'text-sky-600 dark:text-sky-400',
    buttonActiveClass: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300',
  },
  {
    type: 'Love',
    emoji: '❤️',
    labelKey: 'social.reaction_love',
    badgeBgClass: 'bg-rose-500',
    textColorClass: 'text-rose-600 dark:text-rose-400',
    buttonActiveClass: 'bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-300',
  },
  {
    type: 'Haha',
    emoji: '😆',
    labelKey: 'social.reaction_haha',
    badgeBgClass: 'bg-amber-400',
    textColorClass: 'text-amber-600 dark:text-amber-400',
    buttonActiveClass: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
  },
  {
    type: 'Wow',
    emoji: '😮',
    labelKey: 'social.reaction_wow',
    badgeBgClass: 'bg-amber-400',
    textColorClass: 'text-amber-600 dark:text-amber-400',
    buttonActiveClass: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
  },
  {
    type: 'Sad',
    emoji: '😢',
    labelKey: 'social.reaction_sad',
    badgeBgClass: 'bg-amber-500',
    textColorClass: 'text-amber-600 dark:text-amber-400',
    buttonActiveClass: 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300',
  },
  {
    type: 'Angry',
    emoji: '😡',
    labelKey: 'social.reaction_angry',
    badgeBgClass: 'bg-orange-600',
    textColorClass: 'text-orange-600 dark:text-orange-400',
    buttonActiveClass: 'bg-orange-50 text-orange-600 dark:bg-orange-500/15 dark:text-orange-300',
  },
]

export const POST_REACTION_MAP: Record<PostReactionType, PostReactionMeta> = POST_REACTIONS.reduce(
  (acc, item) => {
    acc[item.type] = item
    return acc
  },
  {} as Record<PostReactionType, PostReactionMeta>,
)

/** Định dạng số lượng gọn kiểu 2,1K / 1K / 1,2M theo ngôn ngữ hiện tại. */
export function formatCompactCount(value: number, language: string): string {
  const isVi = language.toLowerCase().startsWith('vi')
  const separator = isVi ? ',' : '.'

  if (value >= 1_000_000) {
    const formatted = (value / 1_000_000).toFixed(1).replace(/\.0$/, '')
    return `${formatted.replace('.', separator)}M`
  }
  if (value >= 1_000) {
    const formatted = (value / 1_000).toFixed(1).replace(/\.0$/, '')
    return `${formatted.replace('.', separator)}K`
  }
  return String(value)
}
