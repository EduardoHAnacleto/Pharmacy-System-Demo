import { MESSAGES, readLocales, SUPPORTED_LOCALES, type SupportedLocale } from './catalog'

/**
 * THE PAGE BEFORE THE APP: index.html and the web manifest, in the build's
 * language.
 *
 * Both are static files, read before any script runs - by the browser for the
 * first paint and the tab's title, by WhatsApp's and Facebook's crawlers for a
 * link preview, by a phone installing the shop to its home screen. They were
 * Portuguese whatever the deployment's language. The build writes them in its
 * default language instead (vite.config.ts, the localizedShell plugin).
 */

/**
 * The build's languages, from VITE_ENABLED_LOCALES: every supported one when
 * it is unset.
 *
 * @throws on a locale with no translations - a typo such as "en-ZN" fails the
 *   build with the reason, as the API refuses to start on one, instead of
 *   quietly shipping without it.
 */
export function buildLocales(value: string | undefined): SupportedLocale[] {
  const { known, unknown } = readLocales(value)

  if (unknown.length > 0) {
    throw new Error(
      `VITE_ENABLED_LOCALES lists ${unknown.map((l) => `"${l}"`).join(', ')}, ` +
        `which has no translations. Use one or more of: ${SUPPORTED_LOCALES.join(', ')}.`,
    )
  }

  return known.length > 0 ? known : [...SUPPORTED_LOCALES]
}

const ENTITIES: Record<string, string> = { '&': '&amp;', '"': '&quot;', '<': '&lt;', '>': '&gt;' }

function escapeHtml(text: string): string {
  return text.replace(/[&"<>]/g, (character) => ENTITIES[character]!)
}

/** index.html with its %APP_LANG%, %APP_TITLE% and %APP_DESCRIPTION% filled in. */
export function localizeIndexHtml(html: string, locale: SupportedLocale): string {
  const { meta } = MESSAGES[locale]
  const values: Record<string, string> = {
    LANG: locale,
    TITLE: escapeHtml(meta.title),
    DESCRIPTION: escapeHtml(meta.description),
  }

  // A function, not a replacement string: a "$" in a message stays a "$".
  return html.replace(/%APP_(LANG|TITLE|DESCRIPTION)%/g, (_token, name: string) => values[name]!)
}

/** The web app manifest: what a phone calls the shop once it is on the home screen. */
export function webManifest(locale: SupportedLocale): string {
  const { meta } = MESSAGES[locale]

  return JSON.stringify(
    {
      name: meta.title,
      short_name: meta.title,
      description: meta.appDescription,
      lang: locale,
      start_url: '/',
      scope: '/',
      display: 'standalone',
      background_color: '#ffffff',
      theme_color: '#0d6efd',
      // The square icon, not the logo: the logo is a wide banner, which a home
      // screen would squeeze into a square tile. 192 and 512 are the two sizes
      // Android asks for.
      icons: [
        { src: '/icon-192.png', sizes: '192x192', type: 'image/png', purpose: 'any' },
        { src: '/icon-512.png', sizes: '512x512', type: 'image/png', purpose: 'any' },
      ],
    },
    null,
    2,
  )
}
