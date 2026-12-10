import { useEffect, useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Mic } from 'lucide-react'
import { CominkLogo } from '../brand/CominkLogo'

const waveBars = [
  { heightClass: 'h-3 bg-sky-500 dark:bg-sky-400', delayClass: '' },
  { heightClass: 'h-5 bg-cyan-500 dark:bg-cyan-400', delayClass: '[animation-delay:0.18s]' },
  { heightClass: 'h-4 bg-emerald-500 dark:bg-emerald-400', delayClass: '[animation-delay:0.36s]' },
  { heightClass: 'h-5 bg-sky-500 dark:bg-sky-400', delayClass: '[animation-delay:0.54s]' },
  { heightClass: 'h-2.5 bg-cyan-500 dark:bg-cyan-400', delayClass: '[animation-delay:0.72s]' },
]

interface OrbitMember {
  id: string
  initials: string
  positionClass: string
  floatDelayClass: string
  avatarSizeClass: string
  ringClass: string
  onlineDot: boolean
  chipKey: string
  pathD: string
  pulseColor: string
  pulseDuration: string
  pulseBegin: string
  pulseKeyPoints: string
}

const ORBIT_MEMBERS: OrbitMember[] = [
  {
    id: 'ma',
    initials: 'MA',
    positionClass: 'left-6 top-6 sm:left-8',
    floatDelayClass: '',
    avatarSizeClass: 'h-11 w-11',
    ringClass: 'border-emerald-400 bg-gradient-to-br from-amber-500 to-orange-500',
    onlineDot: true,
    chipKey: 'landing.orbit_chip_speaking',
    pathD: 'M 200 150 Q 130 95 66 56',
    pulseColor: '#38BDF8',
    pulseDuration: '2.6s',
    pulseBegin: '0s',
    pulseKeyPoints: '0;1',
  },
  {
    id: 'kh',
    initials: 'KH',
    positionClass: 'right-6 top-7 sm:right-8',
    floatDelayClass: '[animation-delay:0.7s]',
    avatarSizeClass: 'h-11 w-11',
    ringClass: 'border-sky-400 bg-gradient-to-br from-indigo-500 to-sky-500',
    onlineDot: true,
    chipKey: 'landing.orbit_chip_new_msg',
    pathD: 'M 200 150 Q 270 95 334 62',
    pulseColor: '#34D399',
    pulseDuration: '3.1s',
    pulseBegin: '0.8s',
    pulseKeyPoints: '1;0',
  },
  {
    id: 'tl',
    initials: 'TL',
    positionClass: 'bottom-20 left-6 sm:left-8',
    floatDelayClass: '[animation-delay:1.4s]',
    avatarSizeClass: 'h-10 w-10',
    ringClass: 'border-cyan-400 bg-gradient-to-br from-emerald-500 to-teal-500',
    onlineDot: false,
    chipKey: 'landing.orbit_chip_photo',
    pathD: 'M 200 150 Q 130 190 66 232',
    pulseColor: '#22D3EE',
    pulseDuration: '2.9s',
    pulseBegin: '1.3s',
    pulseKeyPoints: '0;1',
  },
  {
    id: 'bd',
    initials: 'BĐ',
    positionClass: 'bottom-20 right-6 sm:right-8',
    floatDelayClass: '[animation-delay:2.1s]',
    avatarSizeClass: 'h-10 w-10',
    ringClass: 'border-rose-400 bg-gradient-to-br from-pink-500 to-rose-500',
    onlineDot: false,
    chipKey: 'landing.orbit_chip_online',
    pathD: 'M 200 150 Q 270 190 334 232',
    pulseColor: '#FB7185',
    pulseDuration: '3.2s',
    pulseBegin: '0.4s',
    pulseKeyPoints: '1;0',
  },
]

function getInitialReducedMotion(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return false
  }
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/**
 * Khung đồ họa Vòng kết nối năng lượng sống động (Kiểu B) ở cột phải Hero:
 * giữ bố cục logo tâm + 4 avatar, bổ sung radar lan tỏa, hạt sáng SVG chạy dọc đường cong
 * và chip trạng thái luân phiên.
 */
export function LandingProductShowcase() {
  const { t } = useTranslation()
  const svgPrefix = useId().replace(/:/g, '')
  const [prefersReducedMotion, setPrefersReducedMotion] = useState(getInitialReducedMotion)
  const [activeChip, setActiveChip] = useState(0)

  // Theo dõi tùy chọn giảm chuyển động của hệ điều hành.
  useEffect(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return
    }
    const mediaQuery = window.matchMedia('(prefers-reduced-motion: reduce)')
    const onChange = (event: MediaQueryListEvent) => setPrefersReducedMotion(event.matches)
    mediaQuery.addEventListener('change', onChange)
    return () => mediaQuery.removeEventListener('change', onChange)
  }, [])

  // Luân phiên làm nổi bật chip trạng thái quanh 4 avatar.
  useEffect(() => {
    if (prefersReducedMotion) {
      return
    }
    const timer = window.setInterval(() => {
      setActiveChip((prev) => (prev + 1) % ORBIT_MEMBERS.length)
    }, 1800)
    return () => window.clearInterval(timer)
  }, [prefersReducedMotion])

  const gradientId = `${svgPrefix}-pulse-grad`

  return (
    <div className="relative mx-auto w-full max-w-md">
      {/* Vầng sáng nền dịu phía sau thẻ */}
      <div
        aria-hidden="true"
        className="pointer-events-none absolute -inset-3 rounded-[2rem] bg-gradient-to-tr from-sky-500/20 via-cyan-400/10 to-emerald-400/15 blur-2xl dark:from-sky-500/20 dark:via-cyan-500/10 dark:to-emerald-500/15"
      />

      <div
        role="img"
        aria-label={t('landing.orbit_aria_label')}
        className="relative flex h-[350px] items-center justify-center overflow-hidden rounded-3xl border border-slate-200/90 bg-white/95 shadow-2xl shadow-sky-900/10 backdrop-blur-md dark:border-slate-800 dark:bg-[#121826]/95 dark:shadow-black/50 sm:h-[370px]"
      >
        {/* Quầng sáng tỏa tâm */}
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_center,rgba(14,165,233,0.16),transparent_68%)]"
        />

        {/* Lớp đường cong SVG nối từ logo Comink tới 4 avatar cùng hạt ánh sáng di chuyển */}
        <svg
          viewBox="0 0 400 320"
          aria-hidden="true"
          className="pointer-events-none absolute inset-x-0 top-0 h-[300px] w-full"
        >
          <defs>
            <linearGradient id={gradientId} x1="0%" y1="0%" x2="100%" y2="100%">
              <stop offset="0%" stopColor="#38BDF8" stopOpacity="0.7" />
              <stop offset="100%" stopColor="#34D399" stopOpacity="0.7" />
            </linearGradient>
          </defs>

          {ORBIT_MEMBERS.map((member) => {
            const pathId = `${svgPrefix}-path-${member.id}`
            return (
              <g key={member.id}>
                <path
                  id={pathId}
                  d={member.pathD}
                  fill="none"
                  stroke={`url(#${gradientId})`}
                  strokeWidth="1.5"
                  strokeDasharray="4 4"
                  strokeOpacity="0.55"
                />
                {!prefersReducedMotion && (
                  <circle r="4" fill={member.pulseColor}>
                    <animateMotion
                      dur={member.pulseDuration}
                      begin={member.pulseBegin}
                      repeatCount="indefinite"
                      keyPoints={member.pulseKeyPoints}
                      keyTimes="0;1"
                    >
                      <mpath href={`#${pathId}`} />
                    </animateMotion>
                  </circle>
                )}
              </g>
            )
          })}
        </svg>

        {/* Cụm radar + quỹ đạo xoay chậm + avatar bồng bềnh + logo tâm */}
        <div
          aria-hidden="true"
          className="relative flex h-full w-full items-center justify-center pb-14"
        >
          <div className="animate-comink-radar absolute h-40 w-40 rounded-full border border-sky-500/40 dark:border-sky-400/50" />
          <div className="animate-comink-radar absolute h-40 w-40 rounded-full border border-cyan-500/35 [animation-delay:1.4s] dark:border-cyan-400/40" />
          <div className="animate-comink-spin-slow absolute h-64 w-64 rounded-full border border-dashed border-sky-500/30 dark:border-sky-400/30" />

          {ORBIT_MEMBERS.map((member, index) => {
            const isChipActive = index === activeChip
            return (
              <div
                key={member.id}
                className={`animate-comink-float absolute flex flex-col items-center gap-1 ${member.positionClass} ${member.floatDelayClass}`}
              >
                <div
                  className={`relative flex ${member.avatarSizeClass} items-center justify-center rounded-full border-2 ${member.ringClass} text-xs font-bold text-white shadow-lg`}
                >
                  {member.initials}
                  {member.onlineDot && (
                    <span className="absolute -bottom-0.5 -right-0.5 h-3 w-3 rounded-full border-2 border-white bg-emerald-400 dark:border-[#121826]" />
                  )}
                </div>
                <span
                  className={`rounded-full px-2 py-0.5 text-[11px] font-semibold transition-all duration-300 ${
                    isChipActive
                      ? 'scale-105 bg-sky-500 text-white shadow-sm shadow-sky-500/30'
                      : 'bg-slate-200/90 text-slate-700 opacity-85 dark:bg-slate-800/90 dark:text-slate-300'
                  }`}
                >
                  {t(member.chipKey)}
                </span>
              </div>
            )
          })}

          {/* Logo Comink nổi bật tại trung tâm */}
          <div className="relative z-10 rounded-3xl shadow-2xl shadow-sky-500/30 ring-4 ring-sky-400/20">
            <CominkLogo size="xl" className="h-20 w-20" />
            <span className="absolute -right-1 -top-1 h-4 w-4 rounded-full border-2 border-white bg-emerald-400 dark:border-[#121826]" />
          </div>
        </div>

        {/* Thanh nổi hiển thị trạng thái thoại & video + sóng âm động */}
        <div className="absolute bottom-4 left-4 right-4 flex items-center justify-between gap-3 rounded-2xl border border-slate-200/90 bg-slate-50/90 px-4 py-2.5 backdrop-blur-md dark:border-slate-800 dark:bg-[#0D1320]/90">
          <div className="flex min-w-0 items-center gap-2.5">
            <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-emerald-500/15 text-emerald-600 dark:text-emerald-400">
              <Mic className="h-4 w-4" />
            </span>
            <div className="min-w-0">
              <p className="truncate text-xs font-bold text-slate-900 dark:text-slate-100">
                {t('landing.orbit_call_title')}
              </p>
              <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                {t('landing.orbit_call_sub')}
              </p>
            </div>
          </div>

          <div className="flex h-5 shrink-0 items-end gap-1" aria-hidden="true">
            {waveBars.map((bar, idx) => (
              <span
                key={idx}
                className={`animate-comink-wave w-1 rounded-full ${bar.heightClass} ${bar.delayClass}`}
              />
            ))}
          </div>
        </div>
      </div>
    </div>
  )
}
