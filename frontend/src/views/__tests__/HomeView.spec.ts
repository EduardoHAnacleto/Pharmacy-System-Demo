import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import i18n from '@/i18n'
import { useSettingsStore } from '@/stores/settings'
import type { ItemPromotion } from '@/types/itemPromotion'
import type { PagedResult } from '@/types/pagedResult'

const getActivePromotionsPaged = vi.fn()

vi.mock('@/services/itemPromotionService', () => ({
  getActivePromotionsPaged: (page: number, pageSize: number, filter: unknown) =>
    getActivePromotionsPaged(page, pageSize, filter),
}))

// jsdom has no IntersectionObserver. The fake keeps the callback so a test can
// play the part of the visitor scrolling to the bottom.
let scrollToBottom: () => void = () => {}
let deliverNothing: () => void = () => {}
const unobserve = vi.fn()

class FakeIntersectionObserver {
  constructor(callback: (entries: Array<{ isIntersecting: boolean }>) => void) {
    scrollToBottom = () => callback([{ isIntersecting: true }])
    deliverNothing = () => callback([])
  }
  observe() {}
  unobserve = unobserve
  disconnect() {}
}

vi.stubGlobal('IntersectionObserver', FakeIntersectionObserver)

// The filters fetch categories on their own and have their own spec. This stub
// keeps the two things HomeView relies on: the change event, and the retry.
const retryCategories = vi.fn()

const PromotionFiltersStub = defineComponent({
  name: 'PromotionFilters',
  emits: ['change'],
  setup(_, { expose }) {
    expose({ retryCategories })
    return () => h('div')
  },
})

const { default: HomeView } = await import('@/views/HomeView.vue')

function promotion(id: number): ItemPromotion {
  return {
    id,
    name: `Promo ${id}`,
    price: 9.9,
    priceBefore: 19.9,
    imageUrl: `/images/promotions/${id}.png`,
    dateStart: '2026-01-01T00:00:00Z',
    dateEnd: '2099-12-31T00:00:00Z',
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
  }
}

function page(items: ItemPromotion[], hasMore: boolean): PagedResult<ItemPromotion> {
  return { items, page: 1, pageSize: 12, totalItems: items.length, hasMore }
}

function mountHome() {
  return mount(HomeView, {
    global: {
      plugins: [i18n],
      // The hero fetches on its own; the grid and the filters have their own specs.
      stubs: { HeroBanner: true, PromotionFilters: PromotionFiltersStub, ProductGrid: true },
    },
  })
}

/** Every list state on screen, by its data-state marker. */
function states(wrapper: VueWrapper) {
  return wrapper.findAll('[data-state]').map((el) => el.attributes('data-state'))
}

function hasGrid(wrapper: VueWrapper) {
  return wrapper.find('product-grid-stub').exists()
}

describe('HomeView list states', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    getActivePromotionsPaged.mockReset()
    retryCategories.mockReset()
  })

  it('says the shop has no live offers instead of leaving a blank band', async () => {
    // What the test stack showed on 2026-11-27: every promotion had expired,
    // and between the filters and the footer there was nothing at all.
    getActivePromotionsPaged.mockResolvedValueOnce(page([], false))

    const wrapper = mountHome()
    await flushPromises()

    expect(states(wrapper)).toEqual(['empty'])
    expect(hasGrid(wrapper)).toBe(false)
  })

  it('does not announce an empty shop before the first answer arrives', async () => {
    // The first render happens before onMounted asks for page one, so at that
    // instant nothing is loading and nothing is on screen. Reading that as
    // "empty" flashes "no offers" at every visitor on every page load.
    getActivePromotionsPaged.mockReturnValueOnce(new Promise(() => {}))

    const wrapper = mountHome()

    expect(states(wrapper)).not.toContain('empty')

    await flushPromises()

    expect(states(wrapper)).toEqual(['loading'])
  })

  it('offers a retry when the first page fails, and the retry loads it', async () => {
    getActivePromotionsPaged
      .mockRejectedValueOnce(new Error('Request failed with status code 502'))
      .mockResolvedValueOnce(page([promotion(1)], false))

    const wrapper = mountHome()
    await flushPromises()

    expect(states(wrapper)).toEqual(['error'])
    // A customer gets words, not the transport's error string.
    expect(wrapper.text()).not.toContain('502')

    await wrapper.find('[data-state="error"] button').trigger('click')
    await flushPromises()

    expect(getActivePromotionsPaged).toHaveBeenNthCalledWith(2, 1, 12, {})
    expect(states(wrapper)).toEqual([])
    expect(hasGrid(wrapper)).toBe(true)
  })

  it('tells a filter that matched nothing apart from an empty shop', async () => {
    getActivePromotionsPaged
      .mockResolvedValueOnce(page([promotion(1)], false))
      .mockResolvedValueOnce(page([], false))

    const wrapper = mountHome()
    await flushPromises()

    wrapper.findComponent(PromotionFiltersStub).vm.$emit('change', { categoryId: 3 })
    await flushPromises()

    // "Clear your filter" and "come back later" are different advice.
    expect(states(wrapper)).toEqual(['noResults'])
  })

  it('counts a price ceiling as a filter too', async () => {
    // The filter that was broken until it was fixed: once it applies, an empty
    // answer has to read as "nothing that cheap", not as an empty shop.
    getActivePromotionsPaged
      .mockResolvedValueOnce(page([promotion(1)], false))
      .mockResolvedValueOnce(page([], false))

    const wrapper = mountHome()
    await flushPromises()

    wrapper.findComponent(PromotionFiltersStub).vm.$emit('change', { maxPrice: 1 })
    await flushPromises()

    expect(getActivePromotionsPaged).toHaveBeenLastCalledWith(1, 12, { maxPrice: 1 })
    expect(states(wrapper)).toEqual(['noResults'])
  })

  it('keeps the grid and offers a retry when a later page fails', async () => {
    getActivePromotionsPaged
      .mockResolvedValueOnce(page([promotion(1)], true))
      .mockRejectedValueOnce(new Error('Network Error'))
      .mockResolvedValueOnce(page([promotion(2)], false))

    const wrapper = mountHome()
    await flushPromises()

    scrollToBottom()
    await flushPromises()

    // The visitor keeps what already loaded; only the next page is missing.
    expect(hasGrid(wrapper)).toBe(true)
    expect(states(wrapper)).toEqual(['loadMoreFailed'])

    await wrapper.find('[data-state="loadMoreFailed"] button').trigger('click')
    await flushPromises()

    expect(getActivePromotionsPaged).toHaveBeenLastCalledWith(2, 12, {})
    expect(states(wrapper)).toEqual([])
  })

  it('retry also recovers the settings and categories that failed alongside the grid', async () => {
    // Seen on the emulator on 2026-11-27: with the API down at page load, the
    // retry brought the offers back under a header reading the default "Loja",
    // with no category chips and no CNPJ, until a full reload.
    const settings = useSettingsStore()
    settings.loaded = true
    settings.error = 'offline'
    const load = vi.spyOn(settings, 'load').mockResolvedValue()

    getActivePromotionsPaged
      .mockRejectedValueOnce(new Error('Network Error'))
      .mockResolvedValueOnce(page([promotion(1)], false))

    const wrapper = mountHome()
    await flushPromises()

    await wrapper.find('[data-state="error"] button').trigger('click')
    await flushPromises()

    expect(load).toHaveBeenCalledTimes(1)
    expect(retryCategories).toHaveBeenCalledTimes(1)
  })

  it('retry leaves the settings alone when they had loaded', async () => {
    // Every "try again" — page N's included — would otherwise refetch them.
    const settings = useSettingsStore()
    settings.loaded = true
    const load = vi.spyOn(settings, 'load')

    getActivePromotionsPaged
      .mockRejectedValueOnce(new Error('Network Error'))
      .mockResolvedValueOnce(page([promotion(1)], false))

    const wrapper = mountHome()
    await flushPromises()

    await wrapper.find('[data-state="error"] button').trigger('click')
    await flushPromises()

    expect(load).not.toHaveBeenCalled()
  })
})

describe('HomeView count and scrolling', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    getActivePromotionsPaged.mockReset()
    unobserve.mockReset()
  })

  function endingIn(days: number): string {
    const end = new Date()
    end.setDate(end.getDate() + days)
    end.setHours(23, 0, 0, 0)
    return end.toISOString()
  }

  it('says how many end this week, once the whole list is in', async () => {
    getActivePromotionsPaged.mockResolvedValueOnce(
      page(
        [
          { ...promotion(1), dateEnd: endingIn(2) },
          { ...promotion(2), dateEnd: endingIn(3) },
          promotion(3),
        ],
        false,
      ),
    )

    const wrapper = mountHome()
    await flushPromises()

    expect(wrapper.find('.results-count').text()).toContain(
      i18n.global.t('home.countEndingSoon', { count: 2 }),
    )
  })

  it('says "one" rather than "1 offers" when a single one ends this week', async () => {
    getActivePromotionsPaged.mockResolvedValueOnce(
      page([{ ...promotion(1), dateEnd: endingIn(2) }, promotion(2)], false),
    )

    const wrapper = mountHome()
    await flushPromises()

    expect(wrapper.find('.results-count').text()).toContain(
      i18n.global.t('home.countEndingSoonOne'),
    )
  })

  it('ignores an observer callback that carries no entries, and stops watching on the way out', async () => {
    getActivePromotionsPaged.mockResolvedValueOnce(page([promotion(1)], true))

    const wrapper = mountHome()
    await flushPromises()

    deliverNothing()
    await flushPromises()
    expect(getActivePromotionsPaged).toHaveBeenCalledTimes(1)

    wrapper.unmount()
    expect(unobserve).toHaveBeenCalled()
  })
})
