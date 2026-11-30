import { readonly, ref } from 'vue'
import { createI18n } from 'vue-i18n'
import { MESSAGES, readLocales, SUPPORTED_LOCALES, type SupportedLocale } from './catalog'

export { SUPPORTED_LOCALES, type SupportedLocale }

/**
 * The languages this build was made for: VITE_ENABLED_LOCALES, the same list
 * as the API's ENABLED_LOCALES - the Docker image and the local scripts pass
 * .env's value in, and Cloudflare Pages has it in its build settings. Unset:
 * every locale the app ships.
 *
 * It is what the storefront knows before the shop's settings arrive. Without
 * it the first paint, and the first request's Accept-Language, were always
 * Portuguese, and an English-only shop flashed Portuguese on every visit. The
 * API's own list replaces it as soon as the settings land: the running
 * deployment has the last word. A locale with no messages never gets here -
 * the build refuses it (src/i18n/shell.ts).
 */
const BUILD_LOCALES: readonly SupportedLocale[] = (() => {
  const { known } = readLocales(import.meta.env.VITE_ENABLED_LOCALES)
  return known.length > 0 ? known : [...SUPPORTED_LOCALES]
})()

/** The build's default language: the first one it was made for. */
export const DEFAULT_LOCALE: SupportedLocale = BUILD_LOCALES[0]!

const enabled = ref<SupportedLocale[]>([...BUILD_LOCALES])

/**
 * The locales this deployment offers, first one the default.
 *
 * Chosen by whoever runs it - ENABLED_LOCALES in .env - and reported by the
 * API with the shop's settings. Until those arrive, the build's own list.
 */
export const enabledLocales = readonly(enabled)

/**
 * Takes the deployment's list, keeping only locales there are messages for.
 * Nothing usable - an older API, a typo - means the build's list, never none.
 */
export function setEnabledLocales(locales: readonly string[] | null | undefined) {
  const { known } = readLocales(locales)

  enabled.value = known.length > 0 ? known : [...BUILD_LOCALES]
}

/**
 * Maps a shop's configured locale onto an enabled one there are messages for.
 *
 * Matches on the language subtag, so a shop set to `en-AU` or plain `en` gets
 * English rather than silently falling back to Portuguese. A locale the
 * deployment has not enabled gets the deployment's default instead.
 */
export function resolveLocale(locale: string | undefined | null): SupportedLocale {
  const fallback = enabled.value[0]!
  if (!locale) return fallback

  const exact = enabled.value.find((l) => l.toLowerCase() === locale.toLowerCase())
  if (exact) return exact

  const language = locale.split('-')[0]?.toLowerCase()

  return enabled.value.find((l) => l.split('-')[0]?.toLowerCase() === language) ?? fallback
}

/**
 * A locale's name in its own language - "Português (Brasil)", "English (New
 * Zealand)" - the way a language picker lists them: someone who cannot read
 * the current language can still find their own.
 */
export function localeName(locale: string): string {
  const name = new Intl.DisplayNames([locale], { type: 'language' }).of(locale) ?? locale
  return name.charAt(0).toLocaleUpperCase(locale) + name.slice(1)
}

const i18n = createI18n({
  // Composition API mode. `legacy: false` is what makes `useI18n()` usable in
  // <script setup> and keeps `t` reactive when the locale changes at runtime.
  legacy: false,
  locale: DEFAULT_LOCALE,
  fallbackLocale: DEFAULT_LOCALE,
  messages: MESSAGES,
})

/**
 * Switches the active locale, and the document's `lang` with it.
 *
 * Called once the shop's settings arrive, so the very first paint is in the
 * build's default language and everything after it is in the shop's own.
 */
export function setLocale(locale: string | undefined | null) {
  const resolved = resolveLocale(locale)

  i18n.global.locale.value = resolved

  if (typeof document !== 'undefined') {
    document.documentElement.lang = resolved
  }
}

export default i18n
