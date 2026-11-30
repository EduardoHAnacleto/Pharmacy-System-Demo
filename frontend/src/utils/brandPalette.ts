/**
 * The CSS variables that paint the site in a shop's colour.
 *
 * A shop picks its colours freely (an <input type="color">), so a colour can be
 * as pale as a highlighter. Used as it is, it works as a fill but not as text:
 * yellow links on a white page cannot be read. So each colour yields a set of
 * variants, worked out here because CSS cannot test contrast:
 *
 * - the colour itself, for fills, with the hover and pressed shades of a
 *   button and the text that goes on it: white, unless white cannot be read
 *   there and black can;
 * - the colour as text by day: itself, darkened only as far as it takes to
 *   read on the white page;
 * - the colour as text by night: Bootstrap's 40% tint, lightened further only
 *   if the dark navbar still swallows it.
 *
 * For Bootstrap's own blue and green - a shop that never picked - every variant
 * comes out exactly as Bootstrap has it (#0b5ed7 on hover, #6ea8fe at night,
 * and so on), so those shops see no change at all.
 *
 * Settings store's applyBranding() writes the result on <html>;
 * assets/bootstrap-theme.css decides which variant each part of the page uses.
 */

export type Rgb = [number, number, number]

const WHITE: Rgb = [255, 255, 255]
const BLACK: Rgb = [0, 0, 0]

/** Where text in the shop's colour sits: the page by day, the navbar (the lightest dark surface) by night. */
const DAY_SURFACE: Rgb = WHITE
const NIGHT_SURFACE: Rgb = [0x2b, 0x30, 0x35]

/** WCAG AA for body text. */
export const MIN_CONTRAST = 4.5

/** Bootstrap's own step from a colour to its dark-mode text: 40% towards white. */
const NIGHT_TINT_STEPS = 8 // of 20, 5% each

/** "#0d6efd" or "#0df", as the API validates them; null for anything else. */
export function parseHex(value: string | null | undefined): Rgb | null {
  const match = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(value?.trim() ?? '')
  if (!match) return null

  const digits = match[1]!.length === 3 ? [...match[1]!].map((d) => d + d).join('') : match[1]!

  return [0, 2, 4].map((i) => parseInt(digits.slice(i, i + 2), 16)) as Rgb
}

function luminance([r, g, b]: Rgb): number {
  const linear = (c: number) => {
    const s = c / 255
    return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
  }
  return 0.2126 * linear(r) + 0.7152 * linear(g) + 0.0722 * linear(b)
}

/** WCAG contrast ratio, 1 to 21. */
export function contrast(a: Rgb, b: Rgb): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (light! + 0.05) / (dark! + 0.05)
}

/** `color` moved a fraction of the way to `target`, the way Sass's mix() does it. */
function mix(color: Rgb, target: Rgb, fraction: number): Rgb {
  return color.map((c, i) => Math.round(c + (target[i]! - c) * fraction)) as Rgb
}

function hex(color: Rgb): string {
  return '#' + color.map((c) => c.toString(16).padStart(2, '0')).join('')
}

function triplet(color: Rgb): string {
  return color.join(', ')
}

/**
 * The first shade, in 5% steps towards `target` from `fromStep` on, that reads
 * on `surface` - or `target` itself when none does. Black reads on the white
 * page and white on the dark navbar, so with the surfaces used here a shade is
 * always found before that.
 */
export function readableOn(color: Rgb, target: Rgb, surface: Rgb, fromStep = 0): Rgb {
  for (let step = fromStep; step < 20; step++) {
    const shade = mix(color, target, step / 20)
    if (contrast(shade, surface) >= MIN_CONTRAST) return shade
  }
  return target
}

/**
 * Every variable for one brand colour, named `--brand-<name>-…`; null when the
 * value is not a colour, so the caller leaves the previous one in place.
 */
export function brandVariables(name: string, value: string): Record<string, string> | null {
  const base = parseHex(value)
  if (!base) return null

  // White unless it fails, as Bootstrap picks the text of a button. Where white
  // fails black always reads: one of the two clears 4.58:1 on any colour. The
  // hover and pressed shades go darker under white text and lighter under
  // black, again as Bootstrap does it.
  const on = contrast(WHITE, base) >= MIN_CONTRAST ? WHITE : BLACK
  const press = on === WHITE ? BLACK : WHITE

  const day = readableOn(base, BLACK, DAY_SURFACE, 0)
  const dayHover = mix(day, BLACK, 0.2)
  const night = readableOn(base, WHITE, NIGHT_SURFACE, NIGHT_TINT_STEPS)
  const nightHover = mix(night, WHITE, 0.2)

  const p = `--brand-${name}`

  return {
    [p]: hex(base),
    [`${p}-rgb`]: triplet(base),
    [`${p}-on`]: hex(on),
    [`${p}-hover`]: hex(mix(base, press, 0.15)),
    [`${p}-active`]: hex(mix(base, press, 0.2)),
    [`${p}-text-day`]: hex(day),
    [`${p}-text-day-rgb`]: triplet(day),
    [`${p}-text-day-hover`]: hex(dayHover),
    [`${p}-text-day-hover-rgb`]: triplet(dayHover),
    [`${p}-text-night`]: hex(night),
    [`${p}-text-night-rgb`]: triplet(night),
    [`${p}-text-night-hover`]: hex(nightHover),
    [`${p}-text-night-hover-rgb`]: triplet(nightHover),
  }
}
