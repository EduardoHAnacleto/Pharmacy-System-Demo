import { describe, expect, it } from 'vitest'
import { fromDateInput, toDateInput } from '@/utils/floatingDate'

describe('floating promotion dates', () => {
  it('reads the calendar date as written, whatever follows it', () => {
    expect(toDateInput('2026-01-01T00:00:00')).toBe('2026-01-01')
    expect(toDateInput('2026-11-26T23:59:59.4338')).toBe('2026-11-26')
    // A "Z" from an older response names the same stored midnight.
    expect(toDateInput('2026-01-01T00:00:00Z')).toBe('2026-01-01')
    expect(toDateInput('2026-01-01')).toBe('2026-01-01')
  })

  it('leaves the input blank for anything it cannot read', () => {
    expect(toDateInput(null)).toBe('')
    expect(toDateInput(undefined)).toBe('')
    expect(toDateInput('')).toBe('')
    expect(toDateInput('not a date')).toBe('')
    // Not a prefix match on any digits: the date part must end where a date does.
    expect(toDateInput('2026-01-011T00:00:00')).toBe('')
  })

  it('writes back the floating midnight of the chosen day, with no zone to reinterpret', () => {
    expect(fromDateInput('2026-12-31')).toBe('2026-12-31T00:00:00')
    expect(toDateInput(fromDateInput('2026-12-31'))).toBe('2026-12-31')
  })
})
