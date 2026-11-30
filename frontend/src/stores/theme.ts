import { computed, ref } from 'vue'
import { defineStore } from 'pinia'

export type Theme = 'light' | 'dark'

/**
 * The cookie that keeps the visitor's choice.
 *
 * index.html reads it too, in the inline script that sets the theme before the
 * first paint: keep the name and the two values in step with that script.
 *
 * Not plain "theme": another app on the same domain - one that sets a cookie
 * with Domain= the parent - could use that name too, and two of them could
 * make the first paint night and the app day.
 */
export const THEME_COOKIE = 'storefront_theme'

/**
 * 400 days, renewed on every visit.
 *
 * A cookie cannot be told never to expire. Without Max-Age it is a session
 * cookie, gone when the browser closes, and Chrome cuts any longer lifetime
 * down to 400 days (RFC 6265bis). Rewriting it on each visit makes the choice
 * last for as long as the visitor keeps coming back.
 */
export const THEME_MAX_AGE_SECONDS = 400 * 24 * 60 * 60

/** The visitor's saved choice, or null when there is none or it is not one of ours. */
export function readThemeCookie(cookies: string): Theme | null {
  for (const pair of cookies.split(';')) {
    const [name, value] = pair.trim().split('=')
    if (name === THEME_COOKIE && (value === 'light' || value === 'dark')) return value
  }

  return null
}

/**
 * The cookie string for a choice.
 *
 * Secure only over https: Safari refuses a Secure cookie written from a plain
 * http page, which is what the local stacks serve. SameSite=Lax because nothing
 * about a colour scheme needs to travel with another site's requests.
 */
export function themeCookie(theme: Theme, protocol: string): string {
  const parts = [
    `${THEME_COOKIE}=${theme}`,
    `Max-Age=${THEME_MAX_AGE_SECONDS}`,
    'Path=/',
    'SameSite=Lax',
  ]
  if (protocol === 'https:') parts.push('Secure')

  return parts.join('; ')
}

/**
 * Day or night mode for the whole site.
 *
 * Bootstrap 5.3 re-colours itself from the data-bs-theme attribute on <html>;
 * the shop's own night-mode adjustments hang off the same attribute (main.css).
 */
/**
 * document.cookie, or nothing where the page may not touch it - a sandboxed
 * iframe throws on the read. This store is created before the app mounts, so
 * an uncaught throw here left the whole shop blank.
 */
function cookies(): string {
  try {
    return document.cookie
  } catch {
    return ''
  }
}

export const useThemeStore = defineStore('theme', () => {
  const saved = readThemeCookie(cookies())

  /** Day unless the visitor has chosen night - never the operating system's setting. */
  const theme = ref<Theme>(saved ?? 'light')
  const isDark = computed(() => theme.value === 'dark')

  function apply() {
    document.documentElement.setAttribute('data-bs-theme', theme.value)
  }

  function save() {
    // Where cookies cannot be written the choice holds for this page only.
    try {
      document.cookie = themeCookie(theme.value, window.location.protocol)
    } catch {
      // Nothing to keep it in.
    }
  }

  function toggle() {
    theme.value = isDark.value ? 'light' : 'dark'
    apply()
    save()
  }

  apply()

  // Renewed on each visit, so a returning visitor's choice does not lapse.
  // Never written before there is a choice: a first visit leaves no cookie.
  if (saved) save()

  return { theme, isDark, toggle }
})
