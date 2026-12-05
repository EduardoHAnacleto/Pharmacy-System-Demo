import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useCartStore } from '@/stores/cart'
import { useSettingsStore } from '@/stores/settings'

const product = (id: number) => ({ id, name: `P${id}`, price: 10, imageUrl: '' })

describe('cart actions', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  it('changes quantities, never below one, and removes lines', () => {
    const cart = useCartStore()
    cart.addItem(product(1))
    cart.addItem(product(2))

    cart.increaseQuantity(1)
    cart.decreaseQuantity(2)
    cart.decreaseQuantity(99)
    cart.increaseQuantity(99)

    expect(cart.items.find((i) => i.id === 1)!.quantity).toBe(2)
    // Down to one, not to zero: removing is its own, deliberate action.
    expect(cart.items.find((i) => i.id === 2)!.quantity).toBe(1)

    cart.removeItem(1)
    expect(cart.items.map((i) => i.id)).toEqual([2])
  })

  it('remembers the fulfilment choice and forgets everything on clear', () => {
    const cart = useCartStore()
    cart.addItem(product(1))

    cart.setDeliveryType('delivery')
    expect(JSON.parse(localStorage.getItem('cart-storage')!).deliveryType).toBe('delivery')

    cart.clearCart()
    expect(cart.items).toEqual([])
    expect(cart.deliveryType).toBe('pickup')
  })

  it('stays empty after a clear when the basket is reloaded, as the cart page does', () => {
    const cart = useCartStore()
    cart.addItem(product(1))
    cart.setDeliveryType('delivery')

    cart.clearCart()
    expect(localStorage.getItem('cart-storage')).toBeNull()

    // A fresh store, as after a reload, and the cart page's own reload.
    setActivePinia(createPinia())
    const reloaded = useCartStore()
    reloaded.loadFromStorage()
    expect(reloaded.items).toEqual([])
    expect(reloaded.deliveryType).toBe('pickup')
  })

  it("follows the shop's pickup setting", () => {
    const settings = useSettingsStore()
    settings.settings.pickupEnabled = false

    expect(useCartStore().pickupEnabled).toBe(false)
  })

  it('starts empty when nothing was saved', () => {
    const cart = useCartStore()

    cart.loadFromStorage()

    expect(cart.items).toEqual([])
  })
})
