import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import {
  brandVariables,
  contrast,
  MIN_CONTRAST,
  parseHex,
  readableOn,
  type Rgb,
} from '@/utils/brandPalette'

const WHITE: Rgb = [255, 255, 255]
const BLACK: Rgb = [0, 0, 0]
const NAVBAR_AT_NIGHT: Rgb = [0x2b, 0x30, 0x35]

describe('parseHex', () => {
  it('reads both forms the API accepts, in either case', () => {
    expect(parseHex('#0d6efd')).toEqual([13, 110, 253])
    expect(parseHex('#0DF')).toEqual([0, 221, 255])
    expect(parseHex(' #ffffff ')).toEqual([255, 255, 255])
  })

  it('refuses anything else', () => {
    for (const value of ['', 'red', '#12345', '0d6efd', '#gggggg', null, undefined]) {
      expect(parseHex(value)).toBeNull()
    }
  })
})

describe('brandVariables', () => {
  it("gives Bootstrap's own blue exactly Bootstrap's own variants", () => {
    // A shop that never picked a colour must see no change at all.
    expect(brandVariables('primary', '#0d6efd')).toEqual({
      '--brand-primary': '#0d6efd',
      '--brand-primary-rgb': '13, 110, 253',
      '--brand-primary-on': '#ffffff',
      '--brand-primary-hover': '#0b5ed7',
      '--brand-primary-active': '#0a58ca',
      '--brand-primary-text-day': '#0d6efd',
      '--brand-primary-text-day-rgb': '13, 110, 253',
      '--brand-primary-text-day-hover': '#0a58ca',
      '--brand-primary-text-day-hover-rgb': '10, 88, 202',
      '--brand-primary-text-night': '#6ea8fe',
      '--brand-primary-text-night-rgb': '110, 168, 254',
      '--brand-primary-text-night-hover': '#8bb9fe',
      '--brand-primary-text-night-hover-rgb': '139, 185, 254',
    })
  })

  it("gives Bootstrap's green its button shades", () => {
    const green = brandVariables('secondary', '#198754')!

    expect(green['--brand-secondary-on']).toBe('#ffffff')
    expect(green['--brand-secondary-hover']).toBe('#157347')
    expect(green['--brand-secondary-active']).toBe('#146c43')
  })

  it('puts black on a pale colour, with lighter rather than darker press shades', () => {
    const yellow = brandVariables('primary', '#ffd60a')!

    expect(yellow['--brand-primary-on']).toBe('#000000')
    expect(yellow['--brand-primary-hover']).toBe('#ffdc2f')
    expect(yellow['--brand-primary-active']).toBe('#ffde3b')
  })

  it('darkens a pale colour by day only as far as reading takes, and never a readable one', () => {
    const yellow = brandVariables('primary', '#ffd60a')!['--brand-primary-text-day']!

    // Half-way to black: the 5% step before it, [140, 118, 6], did not read.
    expect(yellow).toBe('#806b05')
    expect(contrast(parseHex(yellow)!, WHITE)).toBeGreaterThanOrEqual(MIN_CONTRAST)
    expect(contrast([140, 118, 6], WHITE)).toBeLessThan(MIN_CONTRAST)

    expect(brandVariables('primary', '#6f42c1')!['--brand-primary-text-day']).toBe('#6f42c1')
  })

  it('lightens a dark colour by night past the usual 40% when the navbar still swallows it', () => {
    const navy = brandVariables('primary', '#000080')!
    const night = parseHex(navy['--brand-primary-text-night'])!
    const fortyPercent: Rgb = [102, 102, 179]

    expect(contrast(fortyPercent, NAVBAR_AT_NIGHT)).toBeLessThan(MIN_CONTRAST)
    expect(contrast(night, NAVBAR_AT_NIGHT)).toBeGreaterThanOrEqual(MIN_CONTRAST)
  })

  it('switches to black text exactly where white stops reading', () => {
    // #767676 is the palest grey white still reads on (4.54:1); one shade paler is not.
    expect(brandVariables('primary', '#767676')!['--brand-primary-on']).toBe('#ffffff')
    expect(brandVariables('primary', '#777777')!['--brand-primary-on']).toBe('#000000')
    expect(contrast(BLACK, [119, 119, 119])).toBeGreaterThanOrEqual(MIN_CONTRAST)
  })

  it('returns nothing for a value that is not a colour', () => {
    expect(brandVariables('primary', 'not a colour')).toBeNull()
  })
})

describe('readableOn', () => {
  it('ends at the target when no shade on the way reads', () => {
    // Darkening towards black on a dark surface only gets worse.
    expect(readableOn([13, 110, 253], BLACK, NAVBAR_AT_NIGHT)).toEqual(BLACK)
  })
})

describe('bootstrap-theme.css', () => {
  it('falls back, before the settings load, to exactly what the palette computes', () => {
    // From disk, relative to the frontend root Vitest runs in: imported, even
    // with ?raw, Vitest's CSS handling hands back ''.
    const themeCss = readFileSync(resolve('src/assets/bootstrap-theme.css'), 'utf8')
    const declared = Object.fromEntries(
      [...themeCss.matchAll(/^\s*(--brand-[a-z-]+):\s*([^;]+);/gm)]
        .filter(([, , value]) => !value!.startsWith('var('))
        .map(([, name, value]) => [name!, value!.trim()]),
    )
    const computed = {
      ...brandVariables('primary', '#0d6efd'),
      ...brandVariables('secondary', '#198754'),
    }

    expect(Object.keys(declared).length).toBeGreaterThan(10)
    // Whole objects, so a mismatch names the variable in the diff.
    expect(declared).toEqual(
      Object.fromEntries(Object.keys(declared).map((name) => [name, computed[name]])),
    )
  })
})
