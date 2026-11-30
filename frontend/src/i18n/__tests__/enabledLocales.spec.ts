import { afterEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import api, { apiError } from '@/services/api'
import i18n, {
  DEFAULT_LOCALE,
  enabledLocales,
  localeName,
  resolveLocale,
  setEnabledLocales,
  setLocale,
} from '@/i18n'

afterEach(() => {
  setEnabledLocales(null)
  setLocale(DEFAULT_LOCALE)
})

describe('enabled locales', () => {
  it('are every locale the app ships until the deployment says otherwise', () => {
    expect(enabledLocales.value).toEqual(['pt-BR', 'en-NZ'])
  })

  it("keep the deployment's order and only locales there are messages for", () => {
    setEnabledLocales(['EN-nz', 'fr-FR', 'en-NZ'])

    expect(enabledLocales.value).toEqual(['en-NZ'])
  })

  it('fall back to all of them, never to none', () => {
    setEnabledLocales(['fr-FR'])
    expect(enabledLocales.value).toEqual(['pt-BR', 'en-NZ'])

    setEnabledLocales([])
    expect(enabledLocales.value).toEqual(['pt-BR', 'en-NZ'])
  })

  it("decide what a shop's locale resolves to, the first one being the default", () => {
    setEnabledLocales(['en-NZ'])

    // Portuguese is not offered here: a shop still set to it gets the default.
    expect(resolveLocale('pt-BR')).toBe('en-NZ')
    expect(resolveLocale('en-AU')).toBe('en-NZ')
    expect(resolveLocale(null)).toBe('en-NZ')

    setLocale('pt-BR')
    expect(i18n.global.locale.value).toBe('en-NZ')
    expect(document.documentElement.lang).toBe('en-NZ')
  })
})

describe('localeName', () => {
  it('names each language in itself, capitalised, as a picker lists them', () => {
    expect(localeName('pt-BR')).toBe('Português (Brasil)')
    expect(localeName('en-NZ')).toBe('English (New Zealand)')
  })
})

describe('apiError', () => {
  it("finds the API's own words, in either shape it sends them", () => {
    expect(apiError({ response: { data: 'Status inválido.' } })).toEqual({
      message: 'Status inválido.',
      field: null,
    })
    expect(
      apiError({
        response: { data: { errors: { Name: ['O nome da categoria é obrigatório.'] } } },
      }),
    ).toEqual({ message: 'O nome da categoria é obrigatório.', field: 'Name' })
  })

  it("names the field that failed, not the action's parameter that went missing with it", () => {
    // What the API answers for a cleared number field.
    const problem = {
      response: {
        data: {
          errors: { dto: ['Campo obrigatório.'], '$.deliveryFee': ['Valor inválido.'] },
        },
      },
    }

    expect(apiError(problem)).toEqual({ message: 'Valor inválido.', field: '$.deliveryFee' })
  })

  it('finds nothing where there is nothing to show', () => {
    expect(apiError({ response: { data: '' } })).toBeNull()
    expect(apiError({ response: { data: { errors: { Name: [] } } } })).toBeNull()
    expect(apiError({ response: { data: { title: 'Not Found' } } })).toBeNull()
    expect(apiError(new Error('timeout of 15000ms exceeded'))).toBeNull()
    expect(apiError(null)).toBeNull()
  })
})

describe('the API client', () => {
  it("asks for the API's messages in the language the page is in", async () => {
    // The client's other interceptor reads the auth store.
    setActivePinia(createPinia())
    const sent: unknown[] = []
    const adapter = api.defaults.adapter
    api.defaults.adapter = async (config) => {
      sent.push(config.headers['Accept-Language'])
      return { data: {}, status: 200, statusText: 'OK', headers: {}, config }
    }

    try {
      await api.get('/anything')
      setLocale('en-NZ')
      await api.get('/anything')
    } finally {
      api.defaults.adapter = adapter
    }

    expect(sent).toEqual(['pt-BR', 'en-NZ'])
  })
})
