import { readdirSync, readFileSync } from 'node:fs'
import { join, relative, resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { parse } from 'vue/compiler-sfc'

/**
 * NO WORDS IN A TEMPLATE THAT DO NOT GO THROUGH vue-i18n
 *
 * A sentence typed straight into a template shows up in Portuguese for a shop
 * set to English, and nothing else notices: the page renders, the tests pass.
 * The Insights page was written that way end to end. This walks every
 * component's template - with Vue's own parser, not a regular expression - and
 * reports:
 *
 * - text between tags that has a letter in it;
 * - visible attributes written out (title, placeholder, aria-label, alt...);
 * - quoted phrases inside {{ }} or a bound visible attribute that are not a
 *   key handed to t().
 */

const VISIBLE_ATTRIBUTES = new Set([
  'title',
  'placeholder',
  'aria-label',
  'aria-description',
  'aria-placeholder',
  'aria-roledescription',
  'aria-valuetext',
  'alt',
  'label',
])

/** Names that read the same in every language. */
const PROPER_NAMES = new Set(['Instagram', 'Facebook', 'WhatsApp'])

// Parser node types (@vue/compiler-core NodeTypes).
const ELEMENT = 1
const TEXT = 2
const INTERPOLATION = 5
const ATTRIBUTE = 6
const DIRECTIVE = 7

type Node = {
  type: number
  content?: string | { content?: string }
  props?: Node[]
  children?: Node[]
  name?: string
  value?: { content: string }
  arg?: { content?: string }
  exp?: { content?: string }
  loc: { start: { line: number } }
}

const hasLetter = (text: string) => /\p{L}/u.test(text)

/**
 * Quoted phrases in an expression that are words for a person, not keys:
 * a space, an ellipsis or a non-ASCII letter - and not the argument of t().
 */
function phrasesIn(expression: string): string[] {
  const withoutKeys = expression
    // A template literal's ${...} is code, not words.
    .replace(/\$\{[^}]*\}/g, '')
    .replace(/\$?t\(\s*(['"`])[^'"`]*\1/g, '')
  return [...withoutKeys.matchAll(/(['"`])((?:(?!\1).)*)\1/g)]
    .map((match) => match[2]!)
    .filter((literal) => hasLetter(literal) && /\s|\.\.\.|…|[^\x00-\x7F]/.test(literal))
}

function walk(node: Node, report: (line: number, what: string) => void) {
  if (node.type === TEXT) {
    const text = String(node.content ?? '').trim()
    if (hasLetter(text) && !PROPER_NAMES.has(text)) report(node.loc.start.line, `text "${text}"`)
  }

  if (node.type === INTERPOLATION) {
    const expression = typeof node.content === 'object' ? (node.content.content ?? '') : ''
    for (const phrase of phrasesIn(expression)) report(node.loc.start.line, `{{ '${phrase}' }}`)
  }

  if (node.type === ELEMENT) {
    for (const prop of node.props ?? []) {
      if (prop.type === ATTRIBUTE && VISIBLE_ATTRIBUTES.has(prop.name!)) {
        const value = prop.value?.content ?? ''
        if (hasLetter(value) && !PROPER_NAMES.has(value)) {
          report(prop.loc.start.line, `${prop.name}="${value}"`)
        }
      }
      if (prop.type === DIRECTIVE && VISIBLE_ATTRIBUTES.has(prop.arg?.content ?? '')) {
        for (const phrase of phrasesIn(prop.exp?.content ?? '')) {
          report(prop.loc.start.line, `:${prop.arg!.content}="'${phrase}'"`)
        }
      }
    }
  }

  for (const child of node.children ?? []) walk(child, report)
}

function components(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name)
    if (entry.isDirectory()) return entry.name === '__tests__' ? [] : components(path)
    return entry.name.endsWith('.vue') ? [path] : []
  })
}

const SRC = resolve('src')

describe('templates', () => {
  it('put every word a visitor or a shopkeeper reads through vue-i18n', () => {
    const found: string[] = []

    for (const file of components(SRC)) {
      const { descriptor } = parse(readFileSync(file, 'utf8'), { filename: file })
      const ast = descriptor.template?.ast as Node | undefined
      if (!ast) continue

      walk(ast, (line, what) => found.push(`${relative(SRC, file)}:${line} ${what}`))
    }

    expect(found).toEqual([])
  })
})

describe('phrasesIn', () => {
  it("keeps t()'s keys and the app's identifiers, and catches words", () => {
    expect(phrasesIn("loading ? t('common.loading') : t('insights.apply')")).toEqual([])
    expect(phrasesIn("open ? 'bi-sun' : 'bi-moon-stars'")).toEqual([])
    expect(phrasesIn("loading ? 'Carregando...' : 'Aplicar agora'")).toEqual([
      'Carregando...',
      'Aplicar agora',
    ])
    expect(phrasesIn("'Até'")).toEqual(['Até'])
    expect(phrasesIn("`${t('weekday.' + day)} ${t('contact.open')}`")).toEqual([])
    expect(phrasesIn('`${name} abre às ${time}`')).toEqual([' abre às '])
  })
})
