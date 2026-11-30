import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import i18n, { DEFAULT_LOCALE, setEnabledLocales, setLocale } from '@/i18n'
import { useSettingsStore } from '@/stores/settings'
import * as service from '@/services/storeSettingsService'
import * as media from '@/services/mediaService'
import type { MediaAsset } from '@/services/mediaService'
import { DEFAULT_SETTINGS, type StoreSettings } from '@/types/storeSettings'
import { MAX_IMAGE_BYTES } from '@/utils/imageUpload'

const { default: AdminSettingsView } = await import('@/views/AdminSettingsView.vue')

const Blank = defineComponent({ render: () => h('div') })

async function mountSettings() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/admin', component: Blank }],
  })
  const wrapper = mount(AdminSettingsView, { global: { plugins: [i18n, router] } })
  await flushPromises()
  return wrapper
}

function shop(overrides: Partial<StoreSettings> = {}): StoreSettings {
  return {
    ...DEFAULT_SETTINGS,
    storeName: 'Loja de Teste',
    tagline: 'Desde 1990',
    deliveryCities: ['Bauru', 'Agudos'],
    openingHours: { '1': [{ open: '08:00', close: '18:00' }] },
    ...overrides,
  }
}

describe('AdminSettingsView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  afterEach(() => {
    vi.restoreAllMocks()
    // A save switches the language; the next test starts in the default again.
    setEnabledLocales(null)
    setLocale(DEFAULT_LOCALE)
  })

  it('offers only the languages this deployment enables, each named in itself', async () => {
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    settings.applyLanguage()

    const wrapper = await mountSettings()
    const options = () =>
      wrapper.findAll<HTMLOptionElement>('#locale option').map((o) => [o.text(), o.element.value])

    expect(options()).toEqual([
      ['Português (Brasil)', 'pt-BR'],
      ['English (New Zealand)', 'en-NZ'],
    ])

    // ENABLED_LOCALES=en-NZ on the API.
    settings.settings = shop({ enabledLocales: ['en-NZ'], locale: 'en-NZ' })
    settings.applyLanguage()
    await flushPromises()

    expect(options()).toEqual([['English (New Zealand)', 'en-NZ']])
  })

  it('switches the whole admin to the language it has just saved', async () => {
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    vi.spyOn(service, 'updateStoreSettings').mockImplementation(async (s) => s as StoreSettings)

    const wrapper = await mountSettings()
    await wrapper.find('#locale').setValue('en-NZ')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(i18n.global.locale.value).toBe('en-NZ')
    expect(wrapper.find('label[for="locale"]').text()).toBe('Language')
  })

  it("loads the shop's settings into the form when they are not in memory yet", async () => {
    vi.spyOn(service, 'getStoreSettings').mockResolvedValue(shop())

    const wrapper = await mountSettings()

    expect((wrapper.find('#store-name').element as HTMLInputElement).value).toBe('Loja de Teste')
    expect((wrapper.find('#tagline').element as HTMLInputElement).value).toBe('Desde 1990')
    expect((wrapper.find('#delivery-cities').element as HTMLTextAreaElement).value).toBe(
      'Bauru\nAgudos',
    )
  })

  it('saves blanks as null, one city per line, and drops days with no hours', async () => {
    // An empty string where the API expects null renders as a blank line on
    // the storefront.
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    const save = vi
      .spyOn(service, 'updateStoreSettings')
      .mockImplementation(async (s) => s as StoreSettings)

    const wrapper = await mountSettings()

    await wrapper.find('#tagline').setValue('   ')
    await wrapper.find('#delivery-cities').setValue('Bauru\n\n  Pederneiras  \n')

    // Monday's only range removed, Tuesday given one: Monday must vanish.
    await wrapper.findAll('button.btn-outline-danger')[0]!.trigger('click')
    // One "add range" button per weekday, Monday first. Found by what it says:
    // other buttons on the screen share its look.
    const addRange = wrapper
      .findAll('button')
      .filter((b) => b.text() === i18n.global.t('admin.addRange'))
    await addRange[1]!.trigger('click')

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    const sent = save.mock.calls[0]![0] as StoreSettings
    expect(sent.tagline).toBeNull()
    expect(sent.deliveryCities).toEqual(['Bauru', 'Pederneiras'])
    expect(sent.openingHours).toEqual({ '2': [{ open: '08:00', close: '18:00' }] })
    expect(wrapper.find('.alert-success').exists()).toBe(true)
  })

  it('sends every field to the API under its own name', async () => {
    // Fourteen text inputs bind through look-alike computed wrappers; one bound
    // to its neighbour's key would save the licence into the manager's name and
    // no other test would notice.
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    const save = vi
      .spyOn(service, 'updateStoreSettings')
      .mockImplementation(async (s) => s as StoreSettings)

    const wrapper = await mountSettings()

    const typed: Record<string, string> = {
      '#store-name': 'Farmácia Nova',
      '#tagline': 'Sempre aberta',
      '#logo-url': 'https://cdn.example/logo.png',
      '#hero-image-url': '/topo.jpg',
      '#primary-color': '#112233',
      '#secondary-color': '#445566',
      '#address': 'Rua A, 1',
      '#settings-city': 'Bauru',
      '#country': 'NZ',
      '#time-zone': 'Pacific/Auckland',
      '#map-query': 'Rua A 1 Bauru',
      '#settings-phone': '(14) 3000-0000',
      '#whatsapp': '5514999990000',
      '#settings-email': 'loja@example.com',
      '#instagram': 'https://instagram.com/loja',
      '#facebook': 'https://facebook.com/loja',
      '#currency': 'NZD',
      '#business-number': '12.345.678/0001-90',
      '#technical-manager': 'Ana Souza',
      '#technical-manager-license': 'CRF-SP 12345',
      '#footer-text': 'Responsável técnico presente.',
    }
    for (const [selector, value] of Object.entries(typed)) {
      await wrapper.find(selector).setValue(value)
    }

    await wrapper.find('#locale').setValue('en-NZ')
    await wrapper.find('#delivery-fee').setValue('7.5')
    await wrapper.find('#min-delivery').setValue('40')
    await wrapper.find('#delivery-enabled').setValue(false)
    await wrapper.find('#pickup-enabled').setValue(false)
    await wrapper.find('#collect-tax-id').setValue(false)
    await wrapper.find('#collect-postal').setValue(false)

    // Monday's range, as an operator would retime it.
    const [open, close] = wrapper.findAll('input[type="time"]')
    await open!.setValue('07:30')
    await close!.setValue('22:00')

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(save.mock.calls[0]![0]).toMatchObject({
      storeName: 'Farmácia Nova',
      tagline: 'Sempre aberta',
      logoUrl: 'https://cdn.example/logo.png',
      heroImageUrl: '/topo.jpg',
      primaryColor: '#112233',
      secondaryColor: '#445566',
      address: 'Rua A, 1',
      city: 'Bauru',
      countryCode: 'NZ',
      timeZone: 'Pacific/Auckland',
      mapQuery: 'Rua A 1 Bauru',
      phone: '(14) 3000-0000',
      whatsAppNumber: '5514999990000',
      email: 'loja@example.com',
      instagramUrl: 'https://instagram.com/loja',
      facebookUrl: 'https://facebook.com/loja',
      currency: 'NZD',
      locale: 'en-NZ',
      deliveryFee: 7.5,
      minDeliveryTotal: 40,
      deliveryEnabled: false,
      pickupEnabled: false,
      collectTaxId: false,
      collectPostalCode: false,
      openingHours: { '1': [{ open: '07:30', close: '22:00' }] },
      businessNumber: '12.345.678/0001-90',
      technicalManagerName: 'Ana Souza',
      technicalManagerLicense: 'CRF-SP 12345',
      footerText: 'Responsável técnico presente.',
    })
  })

  it("refuses, on the hero picture's own field, an address the API would refuse", async () => {
    // The API's rule, compiled the way a browser compiles a pattern attribute.
    // A typo in it would not fail loudly: an invalid pattern is simply ignored.
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true

    const wrapper = await mountSettings()
    const input = wrapper.find<HTMLInputElement>('#hero-image-url')
    const refused = async (value: string) => {
      await input.setValue(value)
      return input.element.validity.patternMismatch
    }

    expect(await refused('/topo.jpg')).toBe(false)
    expect(await refused('https://cdn.example/topo.webp')).toBe(false)
    expect(await refused('topo.jpg')).toBe(true)
    expect(await refused('//cdn.example/topo.jpg')).toBe(true)
    expect(await refused('javascript:alert(1)')).toBe(true)
    // Blank is not a mismatch: it means "use the placeholder".
    expect(await refused('')).toBe(false)
  })

  describe('the hero picture, uploaded', () => {
    const ON_THE_BUCKET = 'https://img.example.com/images/promotions/abc.webp'

    function asset(url = ON_THE_BUCKET): MediaAsset {
      return {
        id: 9,
        url,
        mimeType: 'image/webp',
        byteSize: 1234,
        isMissing: false,
        createdAt: '2026-11-28T00:00:00Z',
      }
    }

    /** As a person choosing a file does: jsdom has no picker to drive. */
    async function choose(wrapper: Awaited<ReturnType<typeof mountSettings>>, size = 1234) {
      const file = new File(['x'], 'topo.webp', { type: 'image/webp' })
      Object.defineProperty(file, 'size', { value: size })

      const input = wrapper.find<HTMLInputElement>('#hero-image-file')
      Object.defineProperty(input.element, 'files', { value: [file] })
      await input.trigger('change')
      await flushPromises()

      return file
    }

    const preview = (wrapper: Awaited<ReturnType<typeof mountSettings>>) =>
      wrapper.find<HTMLImageElement>('img.hero-preview')

    it('writes the address it was given into the field, and saves it with the form', async () => {
      const settings = useSettingsStore()
      settings.settings = shop()
      settings.loaded = true
      const upload = vi.spyOn(media, 'uploadImage').mockResolvedValue(asset())
      const save = vi
        .spyOn(service, 'updateStoreSettings')
        .mockImplementation(async (s) => s as StoreSettings)

      const wrapper = await mountSettings()
      expect(preview(wrapper).exists()).toBe(false)

      const file = await choose(wrapper)

      expect(upload).toHaveBeenCalledWith(file)
      expect(wrapper.find<HTMLInputElement>('#hero-image-url').element.value).toBe(ON_THE_BUCKET)
      expect(preview(wrapper).attributes('src')).toBe(ON_THE_BUCKET)
      expect(wrapper.find('[role="status"]').text()).toBe(i18n.global.t('admin.heroImageUploaded'))

      // Nothing saved by the upload itself: the form does that, with the rest.
      expect(save).not.toHaveBeenCalled()

      await wrapper.find('form').trigger('submit')
      await flushPromises()

      expect(save.mock.calls[0]![0]).toMatchObject({ heroImageUrl: ON_THE_BUCKET })
    })

    it('refuses a picture over the limit before sending a byte of it', async () => {
      const settings = useSettingsStore()
      settings.settings = shop({ heroImageUrl: '/topo.jpg' })
      settings.loaded = true
      const upload = vi.spyOn(media, 'uploadImage')

      const wrapper = await mountSettings()
      await choose(wrapper, MAX_IMAGE_BYTES + 1)

      expect(upload).not.toHaveBeenCalled()
      expect(wrapper.find('[role="alert"]').text()).toBe(
        i18n.global.t('admin.imageTooLarge', { size: '5,1', max: '5' }),
      )
      // The field keeps what it held.
      expect(wrapper.find<HTMLInputElement>('#hero-image-url').element.value).toBe('/topo.jpg')
    })

    it("shows the API's own reason when the upload is refused, or a generic one", async () => {
      const settings = useSettingsStore()
      settings.settings = shop()
      settings.loaded = true
      vi.spyOn(media, 'uploadImage')
        .mockRejectedValueOnce({
          response: { data: 'Formato de imagem inválido. Envie JPEG, PNG ou WebP.' },
        })
        .mockRejectedValueOnce(new Error('offline'))
        .mockResolvedValueOnce(asset())

      const wrapper = await mountSettings()
      const alert = () => wrapper.find('[role="alert"]')

      await choose(wrapper)
      expect(alert().text()).toBe('Formato de imagem inválido. Envie JPEG, PNG ou WebP.')

      await choose(wrapper)
      expect(alert().text()).toBe(i18n.global.t('errors.uploadImage'))
      expect(wrapper.find<HTMLInputElement>('#hero-image-url').element.value).toBe('')

      // The same file chosen again is still a choice: the input is a new one.
      await choose(wrapper)
      expect(alert().exists()).toBe(false)
      expect(wrapper.find<HTMLInputElement>('#hero-image-url').element.value).toBe(ON_THE_BUCKET)
    })

    it('holds the Save button while the picture is on its way', async () => {
      // Saved meanwhile, the form would leave out the address about to arrive.
      const settings = useSettingsStore()
      settings.settings = shop()
      settings.loaded = true
      let finish: (value: MediaAsset) => void = () => {}
      vi.spyOn(media, 'uploadImage').mockReturnValue(
        new Promise<MediaAsset>((resolve) => (finish = resolve)),
      )

      const wrapper = await mountSettings()
      const button = wrapper.find('#hero-image-file + button')
      await choose(wrapper)

      expect(button.text()).toBe(i18n.global.t('admin.heroImageUploading'))
      expect(button.attributes('disabled')).toBeDefined()
      expect(wrapper.find('button[type="submit"]').attributes('disabled')).toBeDefined()

      finish(asset())
      await flushPromises()

      expect(button.text()).toBe(i18n.global.t('admin.heroImageUpload'))
      expect(wrapper.find('button[type="submit"]').attributes('disabled')).toBeUndefined()
    })

    it('previews the saved picture, then a typed address once it is left, not each keystroke', async () => {
      const settings = useSettingsStore()
      settings.settings = shop({ heroImageUrl: '/topo.jpg' })
      settings.loaded = true

      const wrapper = await mountSettings()
      const input = wrapper.find<HTMLInputElement>('#hero-image-url')
      // Keystrokes only. setValue would also fire change, which a browser
      // fires when the field is left.
      const type = async (value: string) => {
        input.element.value = value
        await input.trigger('input')
      }
      expect(preview(wrapper).attributes('src')).toBe('/topo.jpg')

      // Typing: each half-written address would be a request for nothing.
      await type('/no')
      expect(preview(wrapper).attributes('src')).toBe('/topo.jpg')

      await type('/novo.jpg')
      await input.trigger('change')
      expect(preview(wrapper).attributes('src')).toBe('/novo.jpg')

      // A picture that will not load is no picture, not a torn icon...
      await preview(wrapper).trigger('error')
      expect(preview(wrapper).exists()).toBe(false)

      // ...and another address gets its own chance.
      await type('/outro.jpg')
      await input.trigger('change')
      expect(preview(wrapper).attributes('src')).toBe('/outro.jpg')
    })
  })

  it('says it is saving while the request is in flight', async () => {
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    let finish: (value: StoreSettings) => void = () => {}
    vi.spyOn(service, 'updateStoreSettings').mockReturnValue(
      new Promise<StoreSettings>((resolve) => (finish = resolve)),
    )

    const wrapper = await mountSettings()
    const submit = wrapper.find('button[type="submit"]')

    await wrapper.find('form').trigger('submit')
    expect(submit.text()).toBe(i18n.global.t('common.saving'))
    expect(submit.attributes('disabled')).toBeDefined()

    finish(shop())
    await flushPromises()
    expect(submit.text()).toBe(i18n.global.t('common.save'))
  })

  it("shows the API's own reason when a save is refused, or a generic one", async () => {
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    vi.spyOn(service, 'updateStoreSettings')
      .mockRejectedValueOnce({ response: { data: 'TimeZone inválido.' } })
      .mockRejectedValueOnce(new Error('offline'))

    const wrapper = await mountSettings()

    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(wrapper.find('.alert-danger').text()).toBe('TimeZone inválido.')

    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(wrapper.find('.alert-danger').text()).toBe(i18n.global.t('admin.saveFailed'))
  })

  it('names the field a validation message is about, by its label on this screen', async () => {
    // The API keys these by property and leaves the field out of the sentence:
    // .NET would have written it in English PascalCase.
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true
    const invalid = (field: string, message: string) => ({
      response: {
        data: { title: 'One or more validation errors occurred.', errors: { [field]: [message] } },
      },
    })
    vi.spyOn(service, 'updateStoreSettings')
      .mockRejectedValueOnce(invalid('StoreName', 'Use no máximo 100 caracteres.'))
      .mockRejectedValueOnce(
        invalid('OpeningHours[1][0].Open', 'Horário deve estar no formato HH:mm.'),
      )
      .mockRejectedValueOnce(invalid('$.somethingElse', 'Valor inválido.'))
      .mockRejectedValueOnce(invalid('$.deliveryFee', 'Valor inválido.'))

    const wrapper = await mountSettings()
    const submit = async () => {
      await wrapper.find('form').trigger('submit')
      await flushPromises()
      return wrapper.find('.alert-danger').text()
    }

    expect(await submit()).toBe('Nome da loja: Use no máximo 100 caracteres.')
    expect(await submit()).toBe('Horário de funcionamento: Horário deve estar no formato HH:mm.')
    expect(await submit()).toBe('Valor inválido.')
    // A JSON path, as a value that does not parse is keyed.
    expect(await submit()).toBe('Taxa de entrega: Valor inválido.')
  })

  it('locks the WhatsApp field, and says why, when the environment owns the number', async () => {
    // Editing a field that has no effect reads as a broken save.
    const settings = useSettingsStore()
    settings.settings = shop({ whatsAppNumberIsManagedByEnvironment: true })
    settings.loaded = true

    const wrapper = await mountSettings()

    expect(wrapper.find('#whatsapp').attributes('readonly')).toBeDefined()
    expect(wrapper.text()).toContain(i18n.global.t('admin.whatsAppManaged'))
  })

  it('follows a reload of the settings elsewhere until the form is saved', async () => {
    const settings = useSettingsStore()
    settings.settings = shop()
    settings.loaded = true

    const wrapper = await mountSettings()

    settings.settings = shop({ storeName: 'Recarregada' })
    await flushPromises()

    expect((wrapper.find('#store-name').element as HTMLInputElement).value).toBe('Recarregada')
  })
})
