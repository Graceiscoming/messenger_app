import { useT } from '../i18n'
import { resolveTheme, updateSettings, useSettings } from '../store/settings'
import { MoonIcon, SunIcon } from './icons'

/** Quick light/dark switch; picks the opposite of the currently resolved theme. */
/** `labelled` adds a text label (the rail shows it when the button expands on hover). */
export default function ThemeToggle({ className = '', labelled = false }: { className?: string; labelled?: boolean }) {
  const { t } = useT()
  const s = useSettings()
  const dark = resolveTheme(s) === 'dark'
  return (
    <button
      className={`icon-btn ${className}`}
      aria-label={dark ? t('theme.toLight') : t('theme.toDark')}
      title={labelled ? undefined : dark ? t('theme.toLight') : t('theme.toDark')}
      onClick={() => updateSettings({ theme: dark ? 'light' : 'dark' })}
    >
      {dark ? <SunIcon /> : <MoonIcon />}
      {labelled && <span className="rail-label" aria-hidden="true">{dark ? t('theme.toLight') : t('theme.toDark')}</span>}
    </button>
  )
}
