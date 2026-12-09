import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import {
  ArrowRight,
  CheckCircle2,
  Download,
  MessageSquare,
  ShieldCheck,
  Smartphone,
  Sparkles,
  Users,
  Video,
} from 'lucide-react'
import { QRCodeSVG } from 'qrcode.react'
import { LandingProductShowcase } from '../components/landing/LandingProductShowcase'
import { Button } from '../components/ui/Button'
import { Card } from '../components/ui/Feedback'
import { APK_DOWNLOAD_URL } from '../config/env'
import { useAuthStore } from '../stores/authStore'
import { toast } from '../stores/toastStore'
import { FeedPage } from './FeedPage'

interface FeatureItem {
  icon: typeof Users
  titleKey: string
  descriptionKey: string
  color: string
  tagKeys: string[]
}

const features: FeatureItem[] = [
  {
    icon: MessageSquare,
    titleKey: 'app.feature_messaging',
    descriptionKey: 'app.feature_messaging_desc',
    color: 'bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-300',
    tagKeys: ['landing.tag_group_chat', 'landing.tag_reactions', 'landing.tag_file_share'],
  },
  {
    icon: Video,
    titleKey: 'app.feature_calls',
    descriptionKey: 'app.feature_calls_desc',
    color: 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-300',
    tagKeys: ['landing.tag_call_1on1', 'landing.tag_call_group', 'landing.tag_call_smooth'],
  },
  {
    icon: Users,
    titleKey: 'app.feature_social',
    descriptionKey: 'app.feature_social_desc',
    color: 'bg-cyan-50 text-cyan-600 dark:bg-cyan-500/15 dark:text-cyan-300',
    tagKeys: ['landing.tag_locket', 'landing.tag_albums', 'landing.tag_feed_media'],
  },
  {
    icon: ShieldCheck,
    titleKey: 'app.feature_identity',
    descriptionKey: 'app.feature_identity_desc',
    color: 'bg-indigo-50 text-indigo-600 dark:bg-indigo-500/15 dark:text-indigo-300',
    tagKeys: ['landing.tag_pin_lock', 'landing.tag_block', 'landing.tag_chat_categories'],
  },
]

/** Trang chủ dành cho khách: giới thiệu trải nghiệm Comink qua mockup tương tác, các trụ cột tính năng và bản Android. */
export function HomePage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const user = useAuthStore((state) => state.user)
  const hasApkUrl = APK_DOWNLOAD_URL.length > 0

  // Người đã đăng nhập thấy thẳng bảng tin chính.
  if (user) {
    return <FeedPage />
  }

  return (
    <div className="space-y-16 py-2 sm:py-6">
      {/* Phần Hero: thông điệp sản phẩm bên trái + cửa sổ minh họa tương tác bên phải */}
      <section className="relative grid grid-cols-1 items-center gap-10 lg:grid-cols-12 lg:gap-10">
        <div
          aria-hidden="true"
          className="pointer-events-none absolute -left-24 -top-16 h-72 w-72 rounded-full bg-sky-400/10 blur-3xl dark:bg-sky-500/10"
        />

        <div className="relative space-y-6 lg:col-span-6">
          <div className="inline-flex items-center gap-2 rounded-full border border-emerald-200/90 bg-emerald-50/90 px-3.5 py-1 text-xs font-semibold text-emerald-700 dark:border-emerald-800/70 dark:bg-emerald-950/60 dark:text-emerald-300">
            <span className="h-2 w-2 animate-pulse rounded-full bg-emerald-500" />
            <span>{t('landing.badge')}</span>
          </div>

          <h1 className="text-3xl font-bold tracking-tight text-slate-900 dark:text-slate-100 sm:text-4xl lg:text-[2.65rem] lg:leading-[1.15]">
            {t('landing.hero_title_start')}
            <span className="bg-gradient-to-r from-sky-600 via-sky-500 to-cyan-500 bg-clip-text text-transparent dark:from-sky-400 dark:via-cyan-300 dark:to-emerald-300">
              {t('landing.hero_title_highlight')}
            </span>
            {t('landing.hero_title_end')}
          </h1>

          <p className="max-w-xl text-sm leading-relaxed text-slate-600 dark:text-slate-300/90 sm:text-base">
            {t('landing.hero_description')}
          </p>

          <div className="flex flex-wrap items-center gap-3">
            <Button size="lg" onClick={() => navigate('/register')}>
              <span>{t('landing.cta_register')}</span>
              <ArrowRight className="h-4 w-4" />
            </Button>
            <Button variant="outline" size="lg" onClick={() => navigate('/login')}>
              {t('landing.cta_login')}
            </Button>
          </div>

          {/* 3 điểm nhấn nhanh thay cho số liệu/trạng thái debug */}
          <div className="flex flex-wrap items-center gap-x-5 gap-y-2 pt-1 text-xs font-medium text-slate-600 dark:text-slate-400">
            <span className="inline-flex items-center gap-1.5">
              <MessageSquare className="h-3.5 w-3.5 text-sky-600 dark:text-sky-400" />
              {t('landing.highlight_chat')}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <Video className="h-3.5 w-3.5 text-emerald-600 dark:text-emerald-400" />
              {t('landing.highlight_calls')}
            </span>
            <span className="inline-flex items-center gap-1.5">
              <Smartphone className="h-3.5 w-3.5 text-cyan-600 dark:text-cyan-400" />
              {t('landing.highlight_sync')}
            </span>
          </div>
        </div>

        <div className="lg:col-span-6">
          <LandingProductShowcase />
        </div>
      </section>

      {/* Phần 4 trụ cột tính năng chính */}
      <section id="features" className="scroll-mt-24 space-y-8">
        <div className="mx-auto max-w-2xl space-y-2.5 text-center">
          <span className="inline-flex items-center gap-1.5 rounded-full bg-sky-50 px-3 py-1 text-xs font-semibold text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
            <Sparkles className="h-3.5 w-3.5" />
            {t('landing.features_eyebrow')}
          </span>
          <h2 className="text-2xl font-bold tracking-tight text-slate-900 dark:text-slate-100 sm:text-3xl">
            {t('landing.features_title')}
          </h2>
          <p className="text-sm leading-relaxed text-slate-600 dark:text-slate-400">
            {t('landing.features_subtitle')}
          </p>
        </div>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {features.map((feature) => (
            <Card
              key={feature.titleKey}
              className="flex h-full flex-col justify-between transition duration-200 hover:-translate-y-0.5 hover:shadow-md"
            >
              <div>
                <div
                  className={`mb-4 flex h-11 w-11 items-center justify-center rounded-xl ${feature.color}`}
                >
                  <feature.icon className="h-5 w-5" />
                </div>
                <h3 className="mb-1.5 text-base font-bold text-slate-900 dark:text-slate-100">
                  {t(feature.titleKey)}
                </h3>
                <p className="text-xs leading-relaxed text-slate-600 dark:text-slate-400">
                  {t(feature.descriptionKey)}
                </p>
              </div>

              <div className="mt-4 flex min-h-[54px] flex-wrap content-start items-start gap-1.5 border-t border-slate-100 pt-3 dark:border-slate-800/80">
                {feature.tagKeys.map((tagKey) => (
                  <span
                    key={tagKey}
                    className="rounded-lg bg-slate-100 px-2 py-0.5 text-[11px] font-medium text-slate-600 dark:bg-slate-800/80 dark:text-slate-300"
                  >
                    {t(tagKey)}
                  </span>
                ))}
              </div>
            </Card>
          ))}
        </div>
      </section>

      {/* Banner đa nền tảng Web & Android + CTA cuối */}
      <section id="mobile-app" className="scroll-mt-24">
        <div className="relative overflow-hidden rounded-3xl bg-gradient-to-br from-sky-700 via-sky-600 to-cyan-600 p-6 text-white shadow-xl shadow-sky-900/15 sm:p-10">
          <div
            aria-hidden="true"
            className="pointer-events-none absolute -right-16 -top-16 h-64 w-64 rounded-full bg-white/10 blur-2xl"
          />

          <div className="relative grid grid-cols-1 items-center gap-8 lg:grid-cols-12">
            <div className="space-y-4 lg:col-span-7">
              <span className="inline-flex items-center gap-1.5 rounded-full bg-white/15 px-3 py-1 text-xs font-semibold text-white">
                <Smartphone className="h-3.5 w-3.5" />
                {t('landing.mobile_eyebrow')}
              </span>

              <h2 className="text-2xl font-bold leading-snug sm:text-3xl">
                {t('landing.mobile_title')}
              </h2>

              <p className="max-w-xl text-sm leading-relaxed text-white/90">
                {t('landing.mobile_desc')}
              </p>

              <div className="flex flex-wrap items-center gap-3 pt-1">
                <button
                  type="button"
                  onClick={() => navigate('/register')}
                  className="inline-flex h-11 items-center justify-center gap-2 rounded-xl bg-white px-5 text-sm font-bold text-sky-700 shadow-sm transition hover:bg-sky-50"
                >
                  <span>{t('landing.mobile_cta_web')}</span>
                  <ArrowRight className="h-4 w-4" />
                </button>

                {hasApkUrl ? (
                  <a
                    href={APK_DOWNLOAD_URL}
                    target="_blank"
                    rel="noopener noreferrer"
                    download
                    className="inline-flex h-11 items-center justify-center gap-2 rounded-xl border border-white/30 bg-white/15 px-5 text-sm font-semibold text-white backdrop-blur-xs transition hover:bg-white/25"
                  >
                    <Download className="h-4 w-4" />
                    <span>{t('landing.mobile_cta_apk')}</span>
                  </a>
                ) : (
                  <button
                    type="button"
                    onClick={() => toast.info(t('apk.not_configured'))}
                    className="inline-flex h-11 items-center justify-center gap-2 rounded-xl border border-white/30 bg-white/15 px-5 text-sm font-semibold text-white backdrop-blur-xs transition hover:bg-white/25"
                  >
                    <Download className="h-4 w-4" />
                    <span>{t('landing.mobile_cta_apk')}</span>
                  </button>
                )}
              </div>
            </div>

            <div className="lg:col-span-5">
              {hasApkUrl ? (
                <div className="mx-auto flex max-w-xs flex-col items-center rounded-2xl border border-white/25 bg-white/15 p-5 text-center backdrop-blur-md">
                  <div className="rounded-xl bg-white p-3 shadow-md">
                    <QRCodeSVG
                      value={APK_DOWNLOAD_URL}
                      size={136}
                      level="M"
                      fgColor="#0F172A"
                      bgColor="#FFFFFF"
                    />
                  </div>
                  <p className="mt-3 text-sm font-bold text-white">
                    {t('landing.mobile_qr_title')}
                  </p>
                  <p className="mt-0.5 text-xs text-white/85">{t('landing.mobile_qr_caption')}</p>
                </div>
              ) : (
                <div className="rounded-2xl border border-white/25 bg-white/15 p-5 backdrop-blur-md">
                  <p className="mb-3 text-sm font-bold text-white">
                    {t('landing.mobile_perk_title')}
                  </p>
                  <ul className="space-y-2.5 text-xs leading-relaxed text-white/90">
                    <li className="flex items-start gap-2">
                      <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0 text-emerald-300" />
                      <span>{t('landing.mobile_perk_1')}</span>
                    </li>
                    <li className="flex items-start gap-2">
                      <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0 text-emerald-300" />
                      <span>{t('landing.mobile_perk_2')}</span>
                    </li>
                    <li className="flex items-start gap-2">
                      <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0 text-emerald-300" />
                      <span>{t('landing.mobile_perk_3')}</span>
                    </li>
                  </ul>
                </div>
              )}
            </div>
          </div>
        </div>
      </section>
    </div>
  )
}
