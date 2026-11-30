import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter, type Router } from 'vue-router'
import i18n from '@/i18n'
import api from '@/services/api'
import { useCartStore } from '@/stores/cart'
import { useCheckoutStore } from '@/stores/checkout'
import { useSettingsStore } from '@/stores/settings'

const track = vi.fn()

vi.mock('@/services/analytics', () => ({
  track: (...args: unknown[]) => track(...args),
}))

const { default: CheckoutView } = await import('@/views/CheckoutView.vue')

const Blank = defineComponent({ render: () => h('div') })

/** A valid CPF, built the way they are issued. */
const VALID_CPF = '52998224725'

let router: Router
let wrapper: VueWrapper
let open: ReturnType<typeof vi.fn>

async function mountCheckout() {
  router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: Blank },
      { path: '/checkout', component: Blank },
    ],
  })
  await router.push('/checkout')
  await router.isReady()

  wrapper = mount(CheckoutView, { global: { plugins: [i18n, router] }, attachTo: document.body })
  await flushPromises()
}

function shop(overrides: Record<string, unknown> = {}) {
  Object.assign(useSettingsStore().settings, {
    storeName: 'Loja de Teste',
    whatsAppNumber: '5514999990000',
    pickupEnabled: true,
    deliveryEnabled: true,
    deliveryFee: 8,
    minDeliveryTotal: 10,
    collectTaxId: true,
    collectPostalCode: true,
    deliveryCities: ['Bauru'],
    ...overrides,
  })
}

/** The interface's own copy, so a wording change does not break these tests. */
const copy = (key: string) => i18n.global.t(key)

const sentMessage = () => decodeURIComponent((open.mock.calls[0]![0] as string).split('?text=')[1]!)

describe('CheckoutView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    track.mockReset()
    open = vi.fn()
    vi.stubGlobal('open', open)
    shop()
    useCartStore().addItem({ id: 4, name: 'Dipirona', price: 7.5, imageUrl: '' })
  })

  afterEach(() => {
    wrapper?.unmount()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  const confirm = () =>
    wrapper
      .findAll('button')
      .find((b) => b.text() === copy('checkout.confirmOrder'))!
      .trigger('click')

  it('says plainly when the shop has no WhatsApp number to send the order to', async () => {
    shop({ whatsAppNumber: '' })
    await mountCheckout()

    await confirm()

    expect(wrapper.text()).toContain(copy('checkout.unavailable'))
    expect(wrapper.find('.modal').exists()).toBe(false)
  })

  it('names what is wrong instead of opening the confirmation', async () => {
    await mountCheckout()

    await wrapper.find('#full-name').setValue('Ana')
    await wrapper.find('#tax-id').setValue('111.111.111-11')
    await confirm()

    expect(wrapper.find('#full-name').classes()).toContain('is-invalid')
    expect(wrapper.find('#tax-id').classes()).toContain('is-invalid')
    expect(wrapper.find('.modal').exists()).toBe(false)
  })

  it.each([
    ['nothing chosen', {}],
    ['on delivery without a card or cash', { paymentMethod: 'onDelivery' }],
    [
      'cash without the change',
      { paymentMethod: 'onDelivery', deliveryPaymentType: 'cash', cashChangeFor: null },
    ],
  ])('refuses a payment with %s', async (_, payment) => {
    await mountCheckout()
    Object.assign(useCheckoutStore(), { fullName: 'Ana Souza', cpf: VALID_CPF, ...payment })

    await confirm()

    expect(wrapper.find('.modal').exists()).toBe(false)
    expect(wrapper.text()).toContain(copy('checkout.paymentInvalid'))
  })

  it('hands a pick-up order to WhatsApp, records it without the customer, and starts over', async () => {
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue({ data: { orderNumber: 'A1B2', total: 7.5 } } as never)
    await mountCheckout()

    await wrapper.find('#payment-method').setValue('pix')
    await wrapper.find('#full-name').setValue('Ana Souza')
    await wrapper.find('#tax-id').setValue(VALID_CPF)
    await confirm()

    expect(track).toHaveBeenCalledWith('checkout_started')
    expect(document.activeElement?.textContent?.trim()).toBe('Confirmar')

    await wrapper.findAll('.modal-footer button')[1]!.trigger('click')
    await flushPromises()

    // The API gets the basket and the city, and nothing that names a person.
    const recorded = post.mock.calls[0]![1] as Record<string, unknown>
    expect(recorded).toMatchObject({
      fulfillmentType: 'pickup',
      paymentMethod: 'pix',
      deliveryCity: null,
      deliveryFee: 0,
    })
    expect(JSON.stringify(recorded)).not.toContain('Ana')
    expect(JSON.stringify(recorded)).not.toContain(VALID_CPF)

    expect(open.mock.calls[0]![0]).toMatch(/^https:\/\/wa\.me\/5514999990000\?text=/)
    const message = sentMessage()
    expect(message).toContain('Loja de Teste')
    expect(message).toContain('#A1B2')
    expect(message).toContain('Ana Souza')
    expect(message).toContain(VALID_CPF)
    expect(message).toContain('Dipirona x1')

    expect(track).toHaveBeenCalledWith('whatsapp_click')
    expect(useCartStore().items).toEqual([])
    await flushPromises()
    expect(router.currentRoute.value.path).toBe('/')
  })

  it('sends a delivery address, a card or cash with change, and still sends when the record fails', async () => {
    // A reporting write must never stop a customer from ordering.
    vi.spyOn(api, 'post').mockRejectedValue(new Error('offline'))
    shop({ deliveryCities: ['Bauru', 'Agudos'] })
    useCartStore().setDeliveryType('delivery')
    useCartStore().increaseQuantity(4)
    await mountCheckout()

    const checkout = useCheckoutStore()
    Object.assign(checkout, {
      fullName: 'Ana Souza',
      cpf: VALID_CPF,
      paymentMethod: 'onDelivery',
      deliveryPaymentType: 'cash',
      cashChangeFor: 50,
    })
    await wrapper.find('#street').setValue('Rua das Flores')
    await wrapper.find('#number').setValue('120')
    await wrapper.find('#neighborhood').setValue('Centro')
    await wrapper.find('#city').setValue('Agudos')
    await wrapper.find('#postal-code').setValue('17000-000')

    await confirm()
    await wrapper.findAll('.modal-footer button')[1]!.trigger('click')
    await flushPromises()

    const message = sentMessage()
    expect(message).not.toContain('#')
    expect(message).toContain('Rua das Flores')
    expect(message).toContain('Agudos')
    expect(message).toContain('17000-000')
    expect(message).toContain(copy('checkout.cash'))
    expect(message).toContain(copy('checkout.changeFor'))
  })

  it('takes a cash delivery through the form itself, complement included, and no tax id when none is collected', async () => {
    // The complement was typed, stored and cleared, and never sent: "apto 12,
    // bloco B" stayed in the browser while the courier stood at the gate.
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue({ data: { orderNumber: 'C3', total: 23 } } as never)
    shop({ collectTaxId: false })
    useCartStore().setDeliveryType('delivery')
    useCartStore().increaseQuantity(4)
    await mountCheckout()

    // The only city served is stated, not offered as a choice.
    expect(wrapper.find('#city').exists()).toBe(false)
    expect(wrapper.text()).toContain(`${copy('checkout.city')}: Bauru`)
    expect(wrapper.find('#tax-id').exists()).toBe(false)

    await wrapper.find('#full-name').setValue('Ana Souza')
    await wrapper.find('#payment-method').setValue('onDelivery')
    await wrapper.find('#delivery-payment').setValue('cash')
    await wrapper.find('#change-for').setValue('50')
    await wrapper.find('#street').setValue('Rua das Flores')
    await wrapper.find('#number').setValue('120')
    await wrapper.find('#complement').setValue('Apto 12, bloco B')
    await wrapper.find('#neighborhood').setValue('Centro')
    await wrapper.find('#postal-code').setValue('17000-000')

    await confirm()
    await wrapper.findAll('.modal-footer button')[1]!.trigger('click')
    await flushPromises()

    const message = sentMessage()
    expect(message).toContain(`${copy('checkout.complement')}: Apto 12, bloco B`)
    const changeLine = message.split('\n').find((line) => line.includes(copy('checkout.changeFor')))
    expect(changeLine).toMatch(/50,00/)
    expect(message).not.toContain(copy('checkout.taxId'))
    expect(post.mock.calls[0]![1]).toMatchObject({
      fulfillmentType: 'delivery',
      paymentMethod: 'cash',
      deliveryCity: 'Bauru',
      deliveryFee: 8,
    })
  })

  it.each([
    ['credit', 'checkout.creditCard'],
    ['debit', 'checkout.debitCard'],
  ])('labels a %s payment on delivery', async (type, label) => {
    vi.spyOn(api, 'post').mockResolvedValue({ data: { orderNumber: 'X', total: 1 } } as never)
    await mountCheckout()
    Object.assign(useCheckoutStore(), {
      fullName: 'Ana Souza',
      cpf: VALID_CPF,
      paymentMethod: 'onDelivery',
      deliveryPaymentType: type,
    })

    await confirm()
    await wrapper.findAll('.modal-footer button')[1]!.trigger('click')
    await flushPromises()

    expect(sentMessage()).toContain(copy(label))
  })

  it('refuses a delivery to a city the shop does not serve', async () => {
    shop({ deliveryCities: ['Bauru', 'Agudos'] })
    useCartStore().setDeliveryType('delivery')
    await mountCheckout()

    Object.assign(useCheckoutStore(), {
      fullName: 'Ana Souza',
      cpf: VALID_CPF,
      paymentMethod: 'pix',
      city: 'Marília',
    })
    await confirm()

    expect(wrapper.text()).toContain(copy('checkout.cityNotServed'))
    expect(wrapper.find('.modal').exists()).toBe(false)
  })

  it('closes the confirmation by the cross, by cancel or by Escape', async () => {
    await mountCheckout()
    Object.assign(useCheckoutStore(), {
      fullName: 'Ana Souza',
      cpf: VALID_CPF,
      paymentMethod: 'pix',
    })

    for (const close of ['.btn-close', '.modal-footer .btn-secondary', 'escape']) {
      await confirm()
      expect(wrapper.find('.modal').exists()).toBe(true)

      if (close === 'escape') await wrapper.find('.modal').trigger('keydown', { key: 'Escape' })
      else await wrapper.find(close).trigger('click')

      expect(wrapper.find('.modal').exists()).toBe(false)
    }
  })

  it('fills in the only city once settings arrive', async () => {
    // A direct visit to /checkout can beat the settings request.
    const settings = useSettingsStore()
    settings.settings.deliveryCities = []
    settings.loaded = false
    await mountCheckout()

    settings.settings.deliveryCities = ['Bauru']
    settings.loaded = true
    await flushPromises()

    expect(useCheckoutStore().city).toBe('Bauru')
  })
})
