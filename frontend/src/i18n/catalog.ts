import enNZ from './locales/en-NZ'
import ptBR from './locales/pt-BR'

// No Vue in this file, nor anything that needs a browser: vite.config.ts reads
// it too, to write index.html and the web manifest in the build's language.

/**
 * Locales the storefront ships with.
 *
 * pt-BR first because it is the language the existing shop runs in and the one
 * every string was written in first. en-NZ exists so the same build can be sold
 * outside Brazil. The API keeps its own list, with the translations of its
 * messages (backend/Localization/EnabledLanguages.cs): the two must agree.
 */
export const SUPPORTED_LOCALES = ['pt-BR', 'en-NZ'] as const

export type SupportedLocale = (typeof SUPPORTED_LOCALES)[number]

/** Every locale's messages; locales.spec.ts keeps them key for key alike. */
export const MESSAGES = { 'pt-BR': ptBR, 'en-NZ': enNZ } satisfies Record<SupportedLocale, unknown>

/**
 * Reads a list of locales - ENABLED_LOCALES, written as "en-NZ,pt-BR", or the
 * API's own array - into the supported ones it names: in its order, spelled as
 * here, without repeats. `unknown` keeps the rest, for a build to refuse.
 */
export function readLocales(list: string | readonly string[] | null | undefined): {
  known: SupportedLocale[]
  unknown: string[]
} {
  const entries = typeof list === 'string' ? list.split(',') : (list ?? [])
  const known: SupportedLocale[] = []
  const unknown: string[] = []

  for (const raw of entries) {
    const entry = raw.trim()
    if (!entry) continue

    const match = SUPPORTED_LOCALES.find((l) => l.toLowerCase() === entry.toLowerCase())
    if (!match) unknown.push(entry)
    else if (!known.includes(match)) known.push(match)
  }

  return { known, unknown }
}
