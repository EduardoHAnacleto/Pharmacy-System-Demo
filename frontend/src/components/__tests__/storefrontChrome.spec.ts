import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import i18n from '@/i18n'
import { useAuthStore } from '@/stores/auth'
import { useCartStore } from '@/stores/cart'
import { useSettingsStore } from '@/stores/settings'
import placeholder from '@/assets/hero-placeholder.svg'

const getHolidays = vi.fn()

vi.mock('@/services/holidayService', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/holidayService')>()),
  getHolidays: (...args: unknown[]) => getHolidays(...args),
}))

const { default: App } = await import('@/App.vue')
const { default: HeroBanner } = await import('@/components/HeroBanner.vue')
const { default: ContactView } = await import('@/views/ContactView.vue')
const { default: AboutView } = await import('@/views/AboutView.vue')

const Blank = defineComponent({ render: () => h('div', 'page') })

function router() {
  return createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: Blank },
      { path: '/cart', name: 'cart', component: Blank },
      { path: '/contact', component: Blank },
      { path: '/about', alias: '/privacy', component: AboutView },
      { path: '/login', component: Blank },
      // As the real router marks the admin's routes.
      { path: '/admin', component: Blank, meta: { requiresAuth: true } },
    ],
  })
}

async function mountWithRouter(component: unknown, path = '/') {
  const r = router()
  await r.push(path)
  await r.isReady()

  return mount(component as never, { global: { plugins: [i18n, r] } })
}

describe('storefront chrome', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    getHolidays.mockReset()
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('frames every page: name and logo, cart count, contact, compliance, social, WhatsApp', async () => {
    const settings = useSettingsStore()
    Object.assign(settings.settings, {
      storeName: 'Loja de Teste',
      logoUrl: '/logo.jpg',
      address: 'Rua das Flores, 120',
      city: 'Bauru',
      phone: '(14) 3333-0000',
      businessNumber: '12.345.678/0001-90',
      technicalManagerName: 'Ana Ribeiro',
      technicalManagerLicense: 'CRF-SP 12345',
      footerText: 'Atendimento farmacêutico',
      instagramUrl: 'https://instagram.com/loja',
      facebookUrl: 'https://facebook.com/loja',
      whatsAppNumber: '5514999990000',
    })

    const cart = useCartStore()
    cart.addItem({ id: 1, name: 'A', price: 1, imageUrl: '' })

    const wrapper = await mountWithRouter(App)
    const text = wrapper.text()

    // The logo heads the offers' band on the home page (HeroBanner); the bar
    // keeps the name only, so the brand is not on the page twice.
    expect(wrapper.find('nav img').exists()).toBe(false)
    expect(wrapper.find('.navbar-brand').text()).toBe('Loja de Teste')
    expect(wrapper.find('.cart-count').attributes('aria-label')).toBe('1 item no carrinho')
    expect(text).toContain('Rua das Flores, 120 · Bauru · (14) 3333-0000')
    expect(text).toContain('12.345.678/0001-90')
    expect(text).toContain('Ana Ribeiro')
    expect(text).toContain('CRF-SP 12345')
    expect(text).toContain('Atendimento farmacêutico')
    expect(wrapper.find('a[aria-label="Instagram"]').exists()).toBe(true)
    expect(wrapper.find('a[aria-label="Facebook"]').exists()).toBe(true)
    expect(wrapper.find('a.whatsapp-float').attributes('href')).toMatch(
      /^https:\/\/wa\.me\/5514999990000\?text=/,
    )

    cart.addItem({ id: 2, name: 'B', price: 1, imageUrl: '' })
    await flushPromises()
    expect(wrapper.find('.cart-count').attributes('aria-label')).toBe('2 itens no carrinho')
  })

  it('keeps a Login button at the right of the bar, outside the collapsing menu', async () => {
    const wrapper = await mountWithRouter(App)

    const account = wrapper.find('.navbar-end a.nav-account')
    expect(account.attributes('href')).toBe('/login')
    expect(account.text()).toBe('Login')
    // Not inside the menu a phone has to open first.
    expect(wrapper.find('#navbarSupportedContent a.nav-account').exists()).toBe(false)
  })

  it('switches the whole site between day and night from a button beside Login', async () => {
    document.cookie = 'storefront_theme=; Max-Age=0; Path=/'
    const wrapper = await mountWithRouter(App)
    const button = wrapper.find('.navbar-end button.nav-theme')

    // One name, pressed or not; the icon shows where a tap goes.
    expect(button.attributes('aria-label')).toBe('Modo noturno')
    expect(button.attributes('aria-pressed')).toBe('false')
    expect(button.attributes('title')).toBe('Mudar para o modo noturno')
    expect(button.find('i').classes()).toContain('bi-moon-stars')
    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('light')

    await button.trigger('click')

    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('dark')
    expect(button.attributes('aria-pressed')).toBe('true')
    expect(button.attributes('title')).toBe('Mudar para o modo diurno')
    expect(button.find('i').classes()).toContain('bi-sun')

    await button.trigger('click')
    expect(document.documentElement.getAttribute('data-bs-theme')).toBe('light')

    document.cookie = 'storefront_theme=; Max-Age=0; Path=/'
  })

  it('takes a shopkeeper already signed in straight to the admin', async () => {
    Object.assign(useAuthStore(), { accessToken: 'token', username: 'admin', role: 'Admin' })

    const wrapper = await mountWithRouter(App)
    const account = wrapper.find('a.nav-account')

    expect(account.attributes('href')).toBe('/admin')
    expect(account.text()).toBe('Administração')
  })

  it('offers anyone signed in but not an admin the Login they can use, not the admin', async () => {
    // The admin's routes let in Admins only: "Administração" sent them to /login.
    Object.assign(useAuthStore(), { accessToken: 'token', username: 'caixa', role: 'Staff' })

    const wrapper = await mountWithRouter(App)

    expect(wrapper.find('a.nav-account').attributes('href')).toBe('/login')
  })

  it('floats the cart and WhatsApp in the corner, the cart counting and spelling out its items', async () => {
    Object.assign(useSettingsStore().settings, { whatsAppNumber: '5514999990000' })
    const wrapper = await mountWithRouter(App)

    const cart = wrapper.find('.floating-actions a.cart-float')
    expect(cart.attributes('href')).toBe('/cart')
    expect(cart.find('.floating-count').exists()).toBe(false)
    expect(cart.text()).toBe('Carrinho de Compras')
    expect(wrapper.find('.floating-actions a.whatsapp-float').attributes('href')).toMatch(
      /^https:\/\/wa\.me\/5514999990000\?text=/,
    )

    const store = useCartStore()
    store.addItem({ id: 1, name: 'A', price: 1, imageUrl: '' })
    store.addItem({ id: 2, name: 'B', price: 1, imageUrl: '' })
    await flushPromises()

    // The badge is for the eye; a screen reader gets the sentence.
    expect(cart.find('.floating-count').text()).toBe('2')
    expect(cart.find('.floating-count').attributes('aria-hidden')).toBe('true')
    expect(cart.find('.visually-hidden').text()).toBe('Carrinho de Compras, 2 itens no carrinho')
  })

  it('keeps the floating buttons off the admin screens', async () => {
    // They would sit over the shopkeeper's forms, offering their own shop's cart.
    Object.assign(useSettingsStore().settings, { whatsAppNumber: '5514999990000' })
    const wrapper = await mountWithRouter(App, '/admin')
    expect(wrapper.find('.floating-actions').exists()).toBe(false)

    // Route matching ignores case; the path prefix check this replaced did not.
    const shouting = await mountWithRouter(App, '/Admin')
    expect(shouting.find('.floating-actions').exists()).toBe(false)
  })

  it('shows them only once the first page is known', async () => {
    // Before the router resolves its first navigation, `route` is "/", which
    // matched nothing: a full load of /admin showed both over the admin.
    Object.assign(useSettingsStore().settings, { whatsAppNumber: '5514999990000' })
    const r = router()
    const wrapper = mount(App as never, { global: { plugins: [i18n, r] } })

    expect(wrapper.find('.floating-actions').exists()).toBe(false)

    await r.push('/')
    await flushPromises()
    expect(wrapper.find('.floating-actions').exists()).toBe(true)
  })

  it('leaves the cart button out on the cart page, and only there', async () => {
    // It would lead back to the page already open, over its lines and totals.
    Object.assign(useSettingsStore().settings, { whatsAppNumber: '5514999990000' })
    const wrapper = await mountWithRouter(App, '/cart')

    expect(wrapper.find('a.cart-float').exists()).toBe(false)
    expect(wrapper.find('.floating-actions a.whatsapp-float').exists()).toBe(true)

    // Leaving the cart through the bar brings it back.
    await wrapper.find('#navbarSupportedContent a[href="/contact"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('.floating-actions a.cart-float').exists()).toBe(true)
  })

  it('leaves no empty corner on the cart page of a shop without WhatsApp', async () => {
    const wrapper = await mountWithRouter(App, '/cart')

    expect(wrapper.find('.floating-actions').exists()).toBe(false)
  })

  it('closes the phone menu once a page is chosen, however it was chosen', async () => {
    // Bootstrap's collapse only closed on its own button: in a single-page app
    // the page changed underneath and the menu stayed open over it.
    const r = router()
    await r.push('/')
    await r.isReady()
    const wrapper = mount(App, { global: { plugins: [i18n, r] } })

    const toggler = wrapper.find('button.navbar-toggler')
    const menu = () => wrapper.find('#navbarSupportedContent')

    expect(toggler.attributes('aria-label')).toBe('Menu')
    expect(menu().classes()).not.toContain('show')

    await toggler.trigger('click')
    expect(menu().classes()).toContain('show')
    expect(toggler.attributes('aria-expanded')).toBe('true')

    // A link in the menu.
    await wrapper.find('a.cart-link').trigger('click')
    await flushPromises()
    expect(r.currentRoute.value.path).toBe('/cart')
    expect(menu().classes()).not.toContain('show')

    // A navigation from anywhere else, such as a button in the page.
    await toggler.trigger('click')
    await r.push('/contact')
    await flushPromises()
    expect(menu().classes()).not.toContain('show')

    // The current page's own link changes no route, and still closes it.
    await toggler.trigger('click')
    const links = wrapper.findAll('#navbarSupportedContent a.nav-link')
    await links[links.length - 1]!.trigger('click')
    await flushPromises()
    expect(menu().classes()).not.toContain('show')

    // And the button closes what it opened.
    await toggler.trigger('click')
    await toggler.trigger('click')
    expect(menu().classes()).not.toContain('show')
  })

  it('prints nothing for what a shop mid-setup has not filled in', async () => {
    const settings = useSettingsStore()
    Object.assign(settings.settings, {
      logoUrl: null,
      address: null,
      city: null,
      phone: null,
      technicalManagerName: 'Ana Ribeiro',
      technicalManagerLicense: null,
      whatsAppNumber: '',
    })

    const wrapper = await mountWithRouter(App)

    expect(wrapper.find('img.navbar-logo').exists()).toBe(false)
    expect(wrapper.find('.cart-count').exists()).toBe(false)
    expect(wrapper.find('a.whatsapp-float').exists()).toBe(false)
    expect(wrapper.find('a[aria-label="Instagram"]').exists()).toBe(false)
    // The manager without a licence number still reads as a sentence.
    expect(wrapper.text()).toContain('Ana Ribeiro')
  })

  it('says who the shop is, how to order from it, and what it keeps', async () => {
    Object.assign(useSettingsStore().settings, {
      storeName: 'Farmácia Central',
      tagline: 'Desde 1990',
      footerText: 'Atendimento farmacêutico',
      address: 'Rua das Flores, 120',
      city: 'Bauru',
      phone: '(14) 3333-0000',
      email: 'contato@central.example',
      businessNumber: '12.345.678/0001-90',
      technicalManagerName: 'Ana Ribeiro',
      technicalManagerLicense: 'CRF-SP 12345',
      pickupEnabled: true,
      deliveryEnabled: true,
    })

    const wrapper = await mountWithRouter(AboutView, '/about')
    const facts = wrapper
      .findAll('dt')
      .map((dt, i) => [dt.text(), wrapper.findAll('dd')[i]!.text()])

    expect(wrapper.find('h2').text()).toBe('Sobre e Privacidade')
    expect(wrapper.text()).toContain('Farmácia Central')
    expect(wrapper.text()).toContain('Desde 1990')
    expect(facts).toEqual([
      ['Endereço', 'Rua das Flores, 120 · Bauru'],
      ['Telefone', '(14) 3333-0000'],
      ['E-mail', 'contato@central.example'],
      ['CNPJ', '12.345.678/0001-90'],
      ['Farmacêutico(a) responsável', 'Ana Ribeiro — CRF-SP 12345'],
    ])
    expect(wrapper.text()).toContain('escolha entre retirar no local ou receber em casa')
    // The privacy statement is still all here.
    expect(wrapper.find('#privacy-title').text()).toBe('Privacidade')
    expect(wrapper.text()).toContain('somente neste dispositivo')
  })

  it('leaves out what the shop has not filled in, and the ways it does not hand orders over', async () => {
    const settings = useSettingsStore()
    Object.assign(settings.settings, {
      storeName: 'Só Retirada',
      address: null,
      city: null,
      phone: null,
      email: null,
      businessNumber: null,
      technicalManagerName: 'Bruno Lima',
      technicalManagerLicense: null,
      pickupEnabled: true,
      deliveryEnabled: false,
    })

    const wrapper = await mountWithRouter(AboutView, '/privacy')

    expect(wrapper.findAll('dt').map((dt) => dt.text())).toEqual(['Farmacêutico(a) responsável'])
    expect(wrapper.find('dd').text()).toBe('Bruno Lima')
    expect(wrapper.text()).toContain('a retirada é no local')

    Object.assign(settings.settings, { pickupEnabled: false, deliveryEnabled: true })
    await flushPromises()
    expect(wrapper.text()).toContain('a entrega é feita no seu endereço')
  })
})

describe('HeroBanner', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  function heroWith(
    overrides: Record<string, unknown>,
    state: { loaded?: boolean; error?: string | null } = {},
  ) {
    const settings = useSettingsStore()
    Object.assign(settings.settings, overrides)
    settings.loaded = state.loaded ?? true
    settings.error = state.error ?? null

    return mount(HeroBanner, { global: { plugins: [i18n] } })
  }

  const promises = (wrapper: ReturnType<typeof heroWith>) =>
    wrapper.findAll('.hero-promises li').map((li) => li.text())

  it('promises nothing until the real settings have arrived', () => {
    // The defaults say "free delivery" for a shop that may charge.
    expect(promises(heroWith({ pickupEnabled: true }, { loaded: false }))).toEqual([])
    expect(promises(heroWith({ pickupEnabled: true }, { error: 'offline' }))).toEqual([])
  })

  it('names one city, counts several, and says when delivery is free', () => {
    expect(
      promises(
        heroWith({
          pickupEnabled: true,
          deliveryEnabled: true,
          deliveryCities: ['Bauru'],
          city: null,
          deliveryFee: 8,
          minDeliveryTotal: 30,
        }),
      ),
    ).toEqual(['Retirada no local', 'Entrega em Bauru', expect.stringContaining('Pedido mínimo')])

    expect(
      promises(
        heroWith({
          pickupEnabled: false,
          deliveryEnabled: true,
          deliveryCities: ['Bauru', 'Agudos'],
          deliveryFee: 0,
        }),
      ),
    ).toEqual(['Entrega em 2 cidades', 'Entrega grátis'])

    expect(
      promises(
        heroWith({
          pickupEnabled: false,
          deliveryEnabled: true,
          deliveryCities: [],
          city: null,
          deliveryFee: 5,
          minDeliveryTotal: 0,
        }),
      ),
    ).toEqual(['Entrega em casa'])
  })

  it("uses the shop's own tagline when it has one", () => {
    expect(heroWith({ tagline: 'Desde 1990' }).find('.hero-sub').text()).toBe('Desde 1990')
  })

  it("shows the shop's name, and the placeholder while it has no picture of its own", () => {
    const hero = heroWith({ storeName: '  Farmácia São João  ', heroImageUrl: null })

    expect(hero.find('.hero-brand').text()).toBe('Farmácia São João')

    // Whatever the build makes of the file: one this small is inlined as a
    // data: URI.
    const picture = hero.find('img.hero-image')
    expect(picture.attributes('src')).toBe(placeholder)
    // Decorative: the name it would announce is right beside it.
    expect(picture.attributes('alt')).toBe('')
  })

  it("shows the picture the shop's settings name", () => {
    const picture = heroWith({ heroImageUrl: '  /topo.jpg ' }).find('img.hero-image')

    expect(picture.attributes('src')).toBe('/topo.jpg')
    expect(picture.classes()).not.toContain('is-waiting')
  })

  it("puts the shop's logo at its head, in place of its picture", () => {
    // One image of the brand: a small picture beside the large logo only
    // repeated it.
    const hero = heroWith({ logoUrl: '/logoFarma.jpg', heroImageUrl: '/topo.jpg' })

    expect(hero.find('img.hero-logo').attributes('src')).toBe('/logoFarma.jpg')
    expect(hero.find('img.hero-image').exists()).toBe(false)
    expect(hero.classes()).toContain('has-logo')

    // Above the title, as the first thing in the band.
    const items = hero.findAll('.hero-layout > *').map((el) => el.classes()[0])
    expect(items.indexOf('hero-logo')).toBeLessThan(items.indexOf('hero-title'))

    // A blank logo setting is no logo: the picture stays, and no empty logo.
    const blank = heroWith({ logoUrl: '   ' })
    expect(blank.find('img.hero-image').exists()).toBe(true)
    expect(blank.find('img.hero-logo').exists()).toBe(false)
  })

  it('falls back to the placeholder when the picture fails, and gives a new address its chance', async () => {
    const hero = heroWith({ heroImageUrl: '/apagada.jpg' })
    const picture = hero.find('img.hero-image')

    await picture.trigger('error')
    expect(picture.attributes('src')).toBe(placeholder)

    // The placeholder failing too has nothing to fall back to: it stays.
    await picture.trigger('error')
    expect(picture.attributes('src')).toBe(placeholder)

    // The operator fixes the address on the admin screen.
    useSettingsStore().settings.heroImageUrl = '/topo.jpg'
    await nextTick()
    expect(picture.attributes('src')).toBe('/topo.jpg')
  })

  it('hides the picture, keeping its box, until the settings have answered', async () => {
    // Otherwise every cold load would flash the placeholder before the shop's
    // own picture.
    const hero = heroWith({}, { loaded: false })
    const picture = hero.find('img.hero-image')

    expect(picture.classes()).toContain('is-waiting')

    useSettingsStore().loaded = true
    await nextTick()
    expect(picture.classes()).not.toContain('is-waiting')
  })

  it('keeps the line for the name while the settings are on their way', () => {
    // The defaults have no name. The line stays, empty, so the title under it
    // does not jump down when the name arrives.
    const brand = heroWith({}, { loaded: false }).find('.hero-brand')

    expect(brand.exists()).toBe(true)
    expect(brand.text()).toBe('')
  })
})

describe('ContactInfo', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    getHolidays.mockReset()
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  function shop(overrides: Record<string, unknown> = {}) {
    const settings = useSettingsStore()
    Object.assign(settings.settings, {
      phone: '+55 (14) 3333-0000',
      whatsAppNumber: '5514999990000',
      email: 'contato@loja.com',
      address: 'Rua das Flores, 120',
      city: 'Bauru',
      mapQuery: null,
      countryCode: 'BR',
      timeZone: 'America/Sao_Paulo',
      openingHours: { '5': [{ open: '08:00', close: '18:00' }] },
      ...overrides,
    })
  }

  it('lists every way to reach the shop, and closes on a public holiday', async () => {
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
    vi.setSystemTime(new Date('2026-11-20T15:00:00Z')) // a Friday, 12:00 in Bauru
    getHolidays.mockResolvedValue([
      { date: '2026-11-20', localName: 'Consciência Negra', name: 'Black Awareness Day' },
    ])
    shop()

    const wrapper = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(getHolidays).toHaveBeenCalledWith(2026, 'BR')
    expect(wrapper.find('a[href^="tel:"]').attributes('href')).toBe('tel:+5514' + '33330000')
    expect(wrapper.find('a[href^="mailto:"]').attributes('href')).toBe('mailto:contato@loja.com')
    expect(wrapper.find('iframe').attributes('src')).toContain(
      encodeURIComponent('Rua das Flores, 120, Bauru'),
    )
    expect(wrapper.text()).toContain('Consciência Negra')
    expect(wrapper.find('.badge').classes()).toContain('bg-danger')

    // The minute ticker stops with the page.
    wrapper.unmount()
    expect(vi.getTimerCount()).toBe(0)
  })

  it("stays open on another region's holiday, and closes on a national one the same day", async () => {
    // Monday 30 November 2026, 12:00 in Wellington: Chatham Islands and
    // Westland Anniversary Days, regional; the shop used to read "Closed" all day.
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
    vi.setSystemTime(new Date('2026-11-29T23:00:00Z'))
    const regional = [
      {
        date: '2026-11-30',
        localName: '',
        name: 'Chatham Islands Anniversary Day',
        global: false,
        counties: ['NZ-CIT'],
      },
      {
        date: '2026-11-30',
        localName: '',
        name: 'Westland Anniversary Day',
        global: false,
        counties: ['NZ-WTC'],
      },
    ]
    getHolidays.mockResolvedValue(regional)
    shop({
      countryCode: 'NZ',
      timeZone: 'Pacific/Auckland',
      openingHours: { '1': [{ open: '08:00', close: '18:00' }] },
    })

    const open = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(open.find('.badge').classes()).toContain('bg-success')
    expect(open.text()).not.toContain('Anniversary Day')
    open.unmount()

    getHolidays.mockResolvedValue([
      ...regional,
      { date: '2026-11-30', localName: '', name: 'A national day', global: true, counties: null },
    ])

    const closed = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(closed.find('.badge').classes()).toContain('bg-danger')
    expect(closed.text()).toContain('A national day')
    closed.unmount()
  })

  it('leaves no ticker behind when the visitor leaves before the holidays arrive', async () => {
    // The ticker used to start after the holiday request: leave first, and
    // onBeforeUnmount had nothing to clear, so a dead page ticked every minute.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    let answer: (value: unknown[]) => void = () => {}
    getHolidays.mockReturnValue(new Promise((resolve) => (answer = resolve)))
    shop()

    const wrapper = mount(ContactView, { global: { plugins: [i18n] } })
    wrapper.unmount()

    answer([])
    await flushPromises()

    expect(vi.getTimerCount()).toBe(0)
  })

  it('offers the landline alone, and names a holiday by its English name when that is all there is', async () => {
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
    vi.setSystemTime(new Date('2026-11-20T15:00:00Z'))
    getHolidays.mockResolvedValue([
      { date: '2026-11-20', localName: '', name: 'Black Awareness Day' },
    ])
    shop({ whatsAppNumber: '' })

    const wrapper = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(wrapper.find('a[href^="tel:"]').exists()).toBe(true)
    expect(wrapper.find('a[href^="https://wa.me"]').exists()).toBe(false)
    expect(wrapper.text()).toContain('Black Awareness Day')
    wrapper.unmount()
  })

  it('offers WhatsApp alone when the shop has no landline', async () => {
    getHolidays.mockResolvedValue([])
    shop({ phone: null })

    const wrapper = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(wrapper.find('a[href^="tel:"]').exists()).toBe(false)
    expect(wrapper.find('a[href^="https://wa.me/5514999990000"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('stays useful when the holiday calendar is down, or the time zone is nonsense', async () => {
    getHolidays.mockRejectedValue(new Error('third party down'))
    shop({
      timeZone: 'Not/AZone',
      openingHours: {},
      phone: null,
      whatsAppNumber: '',
      email: null,
      address: null,
      city: null,
    })

    const wrapper = mount(ContactView, { global: { plugins: [i18n] } })
    await flushPromises()

    expect(wrapper.find('iframe').exists()).toBe(false)
    expect(wrapper.text()).toContain('Fechado')
    wrapper.unmount()
  })
})
