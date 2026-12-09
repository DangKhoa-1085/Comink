import { Link, useLocation, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { Languages, Moon, Sun } from 'lucide-react'
import { useLanguage } from '../../hooks/useLanguage'
import { useTheme } from '../../hooks/useTheme'
import { CominkLogo } from '../brand/CominkLogo'
import { Button } from '../ui/Button'

/** Thanh điều hướng tối giản cho khách chưa đăng nhập (Trang giới thiệu, Đăng nhập, Đăng ký). */
export function AppHeader() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const location = useLocation()
  const { isDark, toggleTheme } = useTheme()
  const { current, toggleLanguage } = useLanguage()
  const isLanding = location.pathname === '/'

  return (
    <header className="sticky top-0 z-40 border-b border-slate-200/80 bg-white/85 backdrop-blur-md dark:border-slate-800 dark:bg-[#121826]/85">
      <div className="relative mx-auto flex h-16 max-w-6xl items-center justify-between gap-2 px-3 sm:gap-3 sm:px-4">
        <Link to="/" aria-label={t('app.title')} className="shrink-0">
          <CominkLogo
            size="sm"
            showWordmark
            className="sm:h-9 sm:w-9"
            wordmarkClassName="text-base sm:text-lg"
          />
        </Link>

        {isLanding && (
          <nav
            aria-label={t('landing.nav_aria_label')}
            className="hidden items-center gap-2 md:flex lg:absolute lg:left-1/2 lg:-translate-x-1/2"
          >
            <a
              href="#features"
              className="inline-flex h-8 items-center rounded-xl px-3 text-xs font-semibold text-slate-600 transition-colors hover:bg-slate-100 hover:text-slate-900 dark:text-slate-300 dark:hover:bg-slate-800 dark:hover:text-slate-100"
            >
              {t('landing.nav_features')}
            </a>
            <a
              href="#mobile-app"
              className="inline-flex h-8 items-center rounded-xl px-3 text-xs font-semibold text-slate-600 transition-colors hover:bg-slate-100 hover:text-slate-900 dark:text-slate-300 dark:hover:bg-slate-800 dark:hover:text-slate-100"
            >
              {t('landing.nav_mobile')}
            </a>
          </nav>
        )}

        <div className="flex shrink-0 items-center gap-1 sm:gap-2">
          <Button
            variant="outline"
            size="sm"
            onClick={toggleLanguage}
            title={t('app.switch_lang')}
            className="px-2 sm:px-3"
          >
            <Languages className="hidden h-4 w-4 text-sky-600 dark:text-sky-400 sm:block" />
            <span className="uppercase">{current}</span>
          </Button>

          <Button
            variant="outline"
            size="sm"
            onClick={toggleTheme}
            title={t('app.toggle_theme')}
            className="px-2 sm:px-3"
          >
            {isDark ? (
              <Sun className="h-4 w-4 text-amber-400" />
            ) : (
              <Moon className="h-4 w-4 text-slate-600" />
            )}
          </Button>

          <Button
            variant="ghost"
            size="sm"
            onClick={() => navigate('/login')}
            className="px-2 sm:px-3"
          >
            {t('nav.login')}
          </Button>
          <Button size="sm" onClick={() => navigate('/register')} className="px-2.5 sm:px-3">
            {t('nav.register')}
          </Button>
        </div>
      </div>
    </header>
  )
}
