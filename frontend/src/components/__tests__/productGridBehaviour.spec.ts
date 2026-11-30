import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import i18n from '@/i18n'
import { useCartStore } from '@/stores/cart'
import type { ItemPromotion } from '@/types/itemPromotion'

const track = vi.fn()
const trackPromotionView = vi.fn()

vi.mock('@/services/analytics', () => ({
  track: (...args: unknown[]) => track(...args),
  trackPromotionView: (...args: unknown[]) => trackPromotionView(...args),
}))

type Callback = (entries: Array<{ isIntersecting: boolean; target: Element }>) => void
let report: Callback = () => {}
const unobserve = vi.fn()
const disconnect = vi.fn()

/** What the grid asked to watch, as a browser would know it. */
const observed = new Set<Element>()

/**
 * Plays the browser: reports an element only if it is being watched.
 *
 * The previous fake had an empty observe() and the test fed the callback by
 * hand, so it checked what happens after an intersection the real grid never
 * produced: it observed its cards before they were rendered, never after, and
 * a shop with one page of offers recorded no views at all.
 */
function intersect(entries: Array<{ isIntersecting: boolean; target: Element }>) {
  report(entries.filter((entry) => observed.has(entry.target)))
}

class FakeIntersectionObserver {
  constructor(callback: Callback) {
    report = callback
  }
  observe(element: Element) {
    observed.add(element)
  }
  unobserve = unobserve
  disconnect = disconnect
}

vi.stubGlobal('IntersectionObserver', FakeIntersectionObserver)

const { default: ProductGrid } = await import('@/components/ProductGrid.vue')

function endingInDays(days: number): string {
  const end = new Date()
  end.setDate(end.getDate() + days)
  end.setHours(23, 0, 0, 0)
  return end.toISOString()
}

function promotion(
  id: number,
  daysLeft: number,
  extra: Partial<ItemPromotion> = {},
): ItemPromotion {
  return {
    id,
    name: `Promo ${id}`,
    price: 9.9,
    priceBefore: 19.9,
    imageUrl: `/images/promotions/${id}.png`,
    dateStart: '2026-01-01T00:00:00Z',
    dateEnd: endingInDays(daysLeft),
    requiresPrescription: false,
    status: 'Active',
    archivedAt: null,
    imageMissing: false,
    sourcePromotionId: null,
    categoryId: 1,
    productType: 'default',
    createdByUserId: 1,
    createdByUserName: 'admin',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: null,
    ...extra,
  }
}

describe('ProductGrid behaviour', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    track.mockReset()
    trackPromotionView.mockReset()
    unobserve.mockReset()
    disconnect.mockReset()
    observed.clear()
  })

  afterEach(() => {
    document.head.querySelectorAll('script[type="application/ld+json"]').forEach((s) => s.remove())
  })

  const mountGrid = (products: ItemPromotion[]) =>
    mount(ProductGrid, { props: { products }, global: { plugins: [i18n] } })

  it('counts down the final week in words, pulsing only on the last two days', () => {
    const wrapper = mountGrid([promotion(1, 0), promotion(2, 1), promotion(3, 4), promotion(4, 30)])

    const badges = wrapper.findAll('.promo-ending__badge')

    expect(badges.map((b) => b.text())).toEqual(['Último dia', 'Termina amanhã', 'Faltam 4 dias'])
    expect(badges.map((b) => b.classes().includes('promo-ending__badge--critical'))).toEqual([
      true,
      true,
      false,
    ])
  })

  it('adds to the cart with the prescription flag, and reports it', async () => {
    const wrapper = mountGrid([promotion(7, 30, { requiresPrescription: true })])

    await wrapper.find('.card-footer button').trigger('click')

    expect(useCartStore().items[0]).toMatchObject({
      id: 7,
      quantity: 1,
      requiresPrescription: true,
    })
    expect(track).toHaveBeenCalledWith('add_to_cart', 7)
  })

  it('watches every card it is mounted with, and the ones a later page adds', async () => {
    // The storefront mounts the grid once the first page is in, so the list
    // never changes length for a shop with up to twelve offers - and the cards
    // were only ever observed on a change of length.
    const wrapper = mountGrid([promotion(1, 30), promotion(2, 30)])
    await flushPromises()

    const card = (id: number) => wrapper.find(`[data-promotion-id="${id}"]`).element
    expect([...observed]).toEqual([card(1), card(2)])

    intersect([{ isIntersecting: true, target: card(2) }])
    expect(trackPromotionView).toHaveBeenCalledWith(2)

    await wrapper.setProps({ products: [promotion(1, 30), promotion(2, 30), promotion(3, 30)] })
    await flushPromises()
    expect(observed.has(card(3))).toBe(true)
  })

  it('counts a view only when a card is actually on screen, once', async () => {
    const wrapper = mountGrid([promotion(5, 30)])
    await flushPromises()
    const card = wrapper.find('[data-promotion-id="5"]').element

    intersect([{ isIntersecting: false, target: card }])
    expect(trackPromotionView).not.toHaveBeenCalled()

    intersect([{ isIntersecting: true, target: card }])
    expect(trackPromotionView).toHaveBeenCalledWith(5)
    expect(unobserve).toHaveBeenCalledWith(card)

    wrapper.unmount()
    expect(disconnect).toHaveBeenCalled()
  })

  it('describes the grid to search engines as products with offers', () => {
    mountGrid([promotion(8, 30)])

    const ld = JSON.parse(
      document.head.querySelector('script[type="application/ld+json"]')!.textContent!,
    )

    expect(ld['@type']).toBe('ItemList')
    expect(ld.itemListElement[0].item.offers.price).toBe(9.9)
  })
})
