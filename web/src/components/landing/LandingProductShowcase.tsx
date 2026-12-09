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

/**
 * Khung đồ họa Vòng kết nối cộng đồng & Sóng âm (Kiểu 2) ở cột phải Hero:
 * biểu trưng cho mạng xã hội kết nối bạn bè và gọi thoại/video thời gian thực.
 */
export function LandingProductShowcase() {
  const { t } = useTranslation()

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

        {/* Cụm quỹ đạo + avatar + logo ở tâm, chừa khoảng trống dưới cho thẻ sóng âm */}
        <div
          aria-hidden="true"
          className="relative flex h-full w-full items-center justify-center pb-14"
        >
          {/* Hai vòng quỹ đạo đồng tâm */}
          <div className="animate-comink-orbit absolute h-44 w-44 rounded-full border border-dashed border-sky-500/35 dark:border-sky-400/40" />
          <div className="animate-comink-orbit absolute h-72 w-72 rounded-full border border-sky-500/20 [animation-delay:1s] dark:border-sky-400/20" />

          {/* Các avatar đại diện bạn bè đang kết nối */}
          <div className="absolute left-7 top-7 flex h-11 w-11 items-center justify-center rounded-full border-2 border-emerald-400 bg-gradient-to-br from-amber-500 to-orange-500 text-xs font-bold text-white shadow-lg sm:left-10">
            MA
            <span className="absolute -bottom-0.5 -right-0.5 h-3 w-3 rounded-full border-2 border-white bg-emerald-400 dark:border-[#121826]" />
          </div>

          <div className="absolute right-7 top-9 flex h-11 w-11 items-center justify-center rounded-full border-2 border-sky-400 bg-gradient-to-br from-indigo-500 to-sky-500 text-xs font-bold text-white shadow-lg sm:right-9">
            KH
            <span className="absolute -bottom-0.5 -right-0.5 h-3 w-3 rounded-full border-2 border-white bg-emerald-400 dark:border-[#121826]" />
          </div>

          <div className="absolute bottom-22 left-7 flex h-10 w-10 items-center justify-center rounded-full border-2 border-cyan-400 bg-gradient-to-br from-emerald-500 to-teal-500 text-xs font-bold text-white shadow-lg sm:left-9">
            TL
          </div>

          <div className="absolute bottom-22 right-7 flex h-10 w-10 items-center justify-center rounded-full border-2 border-rose-400 bg-gradient-to-br from-pink-500 to-rose-500 text-xs font-bold text-white shadow-lg sm:right-10">
            BĐ
          </div>

          {/* Logo Comink nổi bật tại trung tâm */}
          <div className="relative z-10 rounded-3xl shadow-2xl shadow-sky-500/30 ring-4 ring-sky-400/20">
            <CominkLogo size="xl" className="h-20 w-20" />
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
