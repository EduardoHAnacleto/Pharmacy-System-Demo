import { describe, expect, it } from 'vitest'
import enNZ from '../locales/en-NZ'
import ptBR from '../locales/pt-BR'

/** Every message key, as a dotted path. */
function keys(messages: object, prefix = ''): string[] {
  return Object.entries(messages).flatMap(([key, value]) =>
    typeof value === 'object' && value !== null
      ? keys(value, `${prefix}${key}.`)
      : [`${prefix}${key}`],
  )
}

describe('locales', () => {
  // A key missing from en-NZ falls back to pt-BR, so an English shop shows a
  // Portuguese sentence in the middle of an English page — which is how the
  // insights screen read before its strings moved into these files.
  it('en-NZ and pt-BR define the same messages', () => {
    expect(keys(enNZ).sort()).toEqual(keys(ptBR).sort())
  })

  it('every operational alert kind the API sends has a sentence', () => {
    const kinds = ['expiring', 'expired-still-active', 'price-not-a-discount', 'missing-image']

    for (const locale of [enNZ, ptBR]) {
      expect(Object.keys(locale.insights.alerts).sort()).toEqual(kinds.sort())
    }
  })
})
