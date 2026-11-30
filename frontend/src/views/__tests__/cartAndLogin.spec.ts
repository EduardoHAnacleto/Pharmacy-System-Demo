import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import i18n from '@/i18n'
import { useAuthStore } from '@/stores/auth'
import { useCartStore } from '@/stores/cart'
import { useSettingsStore } from '@/stores/settings'

const track = vi.fn()

vi.mock('@/services/analytics', () => ({
  track: (...args: unknown[]) => track(...args),
}))

const { default: CartView } = await import('@/views/CartView.vue')
const { default: AdminLoginView } = await import('@/views/AdminLoginView.vue')

const Blank = defineComponent({ render: () => h('div') })

async function mountAt(component: unknown, path: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: Blank },
      { path: '/cart', component: Blank },
      { path: '/checkout', component: Blank },
      { path: '/login', component: Blank },
      { path: '/admin', component: Blank },
      { path: '/admin/insights', component: Blank },
    ],
  })

  await router.push(path)
  await router.isReady()

  const wrapper = mount(component as never, { global: { plugins: [i18n, router] } })
  await flushPromises()

  return { wrapper, router }
}

function shop(overrides: Record<string, unknown> = {}) {
  Object.assign(useSettingsStore().settings, {
    pickupEnabled: true,
    deliveryEnabled: true,
    deliveryFee: 8,
    minDeliveryTotal: 30,
    ...overrides,
  })
}

describe('CartView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
    track.mockReset()
    shop()
  })

  it('points an empty cart back at the shop, and reports no view', async () => {
    const { wrapper } = await mountAt(CartView, '/cart')

    expect(wrapper.text()).toContain('Seu carrinho está vazio.')
    expect(track).not.toHaveBeenCalled()
  })

  it('adjusts lines, totals them and warns once about a prescription', async () => {
    const cart = useCartStore()
    cart.addItem({
      id: 1,
      name: 'Amoxicilina',
      price: 20,
      imageUrl: '',
      requiresPrescription: true,
    })
    cart.addItem({ id: 2, name: 'Sabonete', price: 5, imageUrl: '' })

    const { wrapper } = await mountAt(CartView, '/cart')
    expect(track).toHaveBeenCalledWith('cart_view')
    expect(wrapper.findAll('.alert-warning')).toHaveLength(1)

    await wrapper.find('button[aria-label="Aumentar quantidade"]').trigger('click')
    expect(cart.items[0]!.quantity).toBe(2)

    await wrapper.find('button[aria-label="Diminuir quantidade"]').trigger('click')
    expect(cart.items[0]!.quantity).toBe(1)

    await wrapper.findAll('button.btn-outline-danger')[1]!.trigger('click')
    expect(cart.items.map((i) => i.id)).toEqual([1])
  })

  it('refuses delivery below the minimum, and adds the fee above it', async () => {
    const cart = useCartStore()
    cart.addItem({ id: 1, name: 'A', price: 20, imageUrl: '' })

    const { wrapper } = await mountAt(CartView, '/cart')

    await wrapper.find('#fulfillment').setValue('delivery')
    expect(cart.deliveryType).toBe('delivery')
    expect(wrapper.find('small.text-danger').exists()).toBe(true)
    expect(wrapper.find('a.btn-success').classes()).toContain('disabled')

    cart.increaseQuantity(1)
    await flushPromises()
    expect(wrapper.find('small.text-danger').exists()).toBe(false)
    expect(wrapper.text()).toMatch(/48,00/)
  })

  it('moves a stored order onto a fulfilment the shop still offers', async () => {
    // A cart lives 24 h in localStorage; the shop can change its mind meanwhile.
    const cart = useCartStore()
    cart.addItem({ id: 1, name: 'A', price: 50, imageUrl: '' })
    cart.setDeliveryType('delivery')
    shop({ deliveryEnabled: false })

    await mountAt(CartView, '/cart')
    expect(cart.deliveryType).toBe('pickup')

    shop({ deliveryEnabled: true, pickupEnabled: false })
    await flushPromises()
    expect(cart.deliveryType).toBe('delivery')
  })
})

describe('AdminLoginView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  async function signIn(path: string, outcome: string | null) {
    const auth = useAuthStore()
    const login = vi.spyOn(auth, 'login').mockResolvedValue(outcome)

    const { wrapper, router } = await mountAt(AdminLoginView, path)

    await wrapper.find('#username').setValue('admin')
    await wrapper.find('#password').setValue('secret')
    await wrapper.find('form').trigger('submit')
    await flushPromises()

    return { wrapper, router, login }
  }

  it('shows why a login failed, and clears the password', async () => {
    const { wrapper, router, login } = await signIn('/login', 'Usuário ou senha incorretos.')

    expect(login).toHaveBeenCalledWith('admin', 'secret')
    expect(wrapper.find('.alert-danger').text()).toBe('Usuário ou senha incorretos.')
    expect((wrapper.find('#password').element as HTMLInputElement).value).toBe('')
    expect(router.currentRoute.value.path).toBe('/login')
  })

  it('returns the admin to the page they were sent from', async () => {
    const { router } = await signIn('/login?redirect=/admin/insights', null)

    expect(router.currentRoute.value.path).toBe('/admin/insights')
  })

  it('never follows a redirect off the site', async () => {
    // A crafted ?redirect= must not bounce a freshly signed-in admin elsewhere.
    const { router } = await signIn('/login?redirect=https://evil.example', null)

    expect(router.currentRoute.value.path).toBe('/admin')
  })
})
