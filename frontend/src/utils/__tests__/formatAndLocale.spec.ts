import { describe, expect, it } from 'vitest'
import { resolveLocale } from '@/i18n'
import { formatDate, formatMoney, formatPercent } from '@/utils/format'

describe('formatting without a shop, or with a broken one', () => {
  it('falls back to Brazilian defaults when there is no settings store at all', () => {
    // No active Pinia: callers outside a component, and these tests.
    expect(formatMoney(9.9)).toContain('9,90')
  })

  it('survives a locale the runtime rejects', () => {
    // A hand-edited settings row must not take the price display down.
    expect(formatDate('2026-11-27T12:00:00Z', 'not a locale!')).not.toBe('—')
    expect(formatPercent(0.123, 'not a locale!')).toBe('12.3%')
  })

  it('shows a dash for a missing or invalid date', () => {
    expect(formatDate(null)).toBe('—')
    expect(formatDate('yesterday-ish')).toBe('—')
  })
})

describe('resolveLocale', () => {
  it.each([
    [null, 'pt-BR'],
    ['EN-nz', 'en-NZ'],
    // Same language, different region: English, not the Portuguese fallback.
    ['en-AU', 'en-NZ'],
    ['en', 'en-NZ'],
    ['fr-FR', 'pt-BR'],
  ])('maps %s to %s', (input, expected) => {
    expect(resolveLocale(input)).toBe(expected)
  })
})
