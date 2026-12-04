import { afterEach, describe, expect, it, vi } from 'vitest'
import { readLocales, SUPPORTED_LOCALES } from '@/i18n/catalog'
import { buildLocales, localizeIndexHtml, webManifest } from '@/i18n/shell'

describe('readLocales', () => {
  it('reads ENABLED_LOCALES as written in .env, or the API as it answers', () => {
    expect(readLocales(' EN-nz, pt-br ,en-NZ,, ')).toEqual({
      known: ['en-NZ', 'pt-BR'],
      unknown: [],
    })
    expect(readLocales(['pt-BR', 'fr-FR'])).toEqual({ known: ['pt-BR'], unknown: ['fr-FR'] })
    expect(readLocales(undefined)).toEqual({ known: [], unknown: [] })
  })
})

describe('buildLocales', () => {
  it('is every locale when VITE_ENABLED_LOCALES is unset, and the list in its order when not', () => {
    expect(buildLocales(undefined)).toEqual([...SUPPORTED_LOCALES])
    expect(buildLocales('')).toEqual([...SUPPORTED_LOCALES])
    expect(buildLocales('en-NZ,pt-BR')).toEqual(['en-NZ', 'pt-BR'])
  })

  it('fails the build on a locale with no translations, naming it and the choices', () => {
    expect(() => buildLocales('pt-BR,en-ZN')).toThrow(
      'VITE_ENABLED_LOCALES lists "en-ZN", which has no translations. Use one or more of: pt-BR, en-NZ.',
    )
  })
})

describe('the page before the app', () => {
  const page =
    '<html lang="%APP_LANG%"><title>%APP_TITLE%</title>' +
    '<meta name="description" content="%APP_DESCRIPTION%" />' +
    '<meta property="og:title" content="%APP_TITLE%" /></html>'

  it("is written in the build's language, every placeholder filled", () => {
    const english = localizeIndexHtml(page, 'en-NZ')

    expect(english).toContain('<html lang="en-NZ">')
    expect(english).toContain('<title>Offers</title>')
    expect(english).toContain('og:title" content="Offers"')
    expect(english).not.toMatch(/%APP_\w+%/)
    expect(localizeIndexHtml(page, 'pt-BR')).toContain('<title>Promoções</title>')
  })

  it('keeps a quote or an ampersand in a message from breaking the markup', () => {
    // "this week's" sits inside content="...": an apostrophe is fine there, a
    // double quote would end the attribute.
    const english = localizeIndexHtml('<meta content="%APP_DESCRIPTION%" />', 'en-NZ')

    expect(english).toBe(
      `<meta content="See this week's offers and put your order together for pick-up or delivery." />`,
    )
    expect(localizeIndexHtml('<t>%APP_TITLE%</t>', 'en-NZ')).toBe('<t>Offers</t>')
  })

  it("names the installed app in the build's language", () => {
    const manifest = JSON.parse(webManifest('en-NZ'))

    expect(manifest).toMatchObject({
      name: 'Offers',
      short_name: 'Offers',
      lang: 'en-NZ',
      start_url: '/',
      display: 'standalone',
    })
    expect(manifest.icons).toEqual([
      expect.objectContaining({ src: '/icon-192.png', sizes: '192x192', type: 'image/png' }),
      expect.objectContaining({ src: '/icon-512.png', sizes: '512x512', type: 'image/png' }),
    ])
    expect(JSON.parse(webManifest('pt-BR')).name).toBe('Promoções')
  })
})

describe('a build for an English-only deployment', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
    vi.resetModules()
  })

  it('starts in English, before the API has said anything', async () => {
    vi.stubEnv('VITE_ENABLED_LOCALES', 'en-NZ')
    vi.resetModules()

    const i18nModule = await import('@/i18n')

    expect(i18nModule.DEFAULT_LOCALE).toBe('en-NZ')
    expect(i18nModule.default.global.locale.value).toBe('en-NZ')
    expect(i18nModule.enabledLocales.value).toEqual(['en-NZ'])

    // An API with nothing usable to say leaves the build's list, not every locale.
    i18nModule.setEnabledLocales(null)
    expect(i18nModule.enabledLocales.value).toEqual(['en-NZ'])

    // The API's own list has the last word.
    i18nModule.setEnabledLocales(['pt-BR', 'en-NZ'])
    expect(i18nModule.enabledLocales.value).toEqual(['pt-BR', 'en-NZ'])
  })
})
