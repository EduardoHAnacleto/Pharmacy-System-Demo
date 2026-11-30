import { describe, expect, it } from 'vitest'
import { SUPPORTED_LOCALES } from '@/i18n'
import enNZ from '@/i18n/locales/en-NZ'
import ptBR from '@/i18n/locales/pt-BR'

/**
 * Every language says everything.
 *
 * vue-i18n does not fail on a missing key: it prints the key itself, or quietly
 * falls back to Portuguese, so a string added to one file only shows up as
 * "admin.newThing" - or in the wrong language - in front of a customer.
 */

type Messages = { [key: string]: string | Messages }

const LOCALES: Record<string, Messages> = { 'pt-BR': ptBR, 'en-NZ': enNZ }

function flatten(messages: Messages, prefix = ''): Record<string, string> {
  const out: Record<string, string> = {}
  for (const [key, value] of Object.entries(messages)) {
    const path = prefix ? `${prefix}.${key}` : key
    if (typeof value === 'string') out[path] = value
    else Object.assign(out, flatten(value, path))
  }
  return out
}

/** The {named} placeholders a message interpolates. */
function placeholders(message: string) {
  return [...message.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort()
}

const flat = Object.fromEntries(
  Object.entries(LOCALES).map(([locale, messages]) => [locale, flatten(messages)]),
)
const reference = flat['pt-BR']!

describe('locale files', () => {
  it('cover exactly the locales the app declares', () => {
    expect(Object.keys(LOCALES).sort()).toEqual([...SUPPORTED_LOCALES].sort())
  })

  for (const [locale, messages] of Object.entries(flat)) {
    it(`${locale} has every key, and no other`, () => {
      expect(Object.keys(messages).sort()).toEqual(Object.keys(reference).sort())
    })

    it(`${locale} leaves no message empty`, () => {
      expect(Object.entries(messages).filter(([, text]) => text.trim() === '')).toEqual([])
    })

    it(`${locale} interpolates the same values as pt-BR`, () => {
      const mismatched = Object.keys(reference).filter(
        (key) =>
          messages[key] !== undefined &&
          placeholders(messages[key]).join() !== placeholders(reference[key]!).join(),
      )
      expect(mismatched).toEqual([])
    })
  }
})
