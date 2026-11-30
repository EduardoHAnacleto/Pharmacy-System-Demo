import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import i18n from '@/i18n'
import { RETRY_DELAYS_MS } from '@/utils/retryDelays'

const getCategories = vi.fn()

vi.mock('@/services/itemPromotionService', () => ({
  getCategories: () => getCategories(),
}))

const { default: PromotionFilters } = await import('@/components/PromotionFilters.vue')

type Exposed = { retryCategories(): Promise<void> }

let wrapper: VueWrapper | null = null

function mountFilters() {
  wrapper = mount(PromotionFilters, { global: { plugins: [i18n] } })
  return wrapper
}

function chipNames(w: VueWrapper) {
  return w.findAll('.chip').map((chip) => chip.text())
}

describe('PromotionFilters categories', () => {
  beforeEach(() => {
    getCategories.mockReset()
  })

  afterEach(() => {
    // Unmounting cancels a queued automatic retry, which would otherwise fire
    // into the next test against a mock that has been reset.
    wrapper?.unmount()
    wrapper = null
    vi.useRealTimers()
  })

  it('fetches the categories again after a failed first attempt', async () => {
    // The API down at page load: no chip row. When the storefront's "try
    // again" brings the offers back, the categories have to come back with
    // them.
    getCategories
      .mockRejectedValueOnce(new Error('Request failed with status code 502'))
      .mockResolvedValueOnce([{ id: 1, name: 'Higiene' }])

    const w = mountFilters()
    await flushPromises()

    expect(chipNames(w)).toEqual([])

    await (w.vm as unknown as Exposed).retryCategories()
    await flushPromises()

    // "All" plus the one category.
    expect(chipNames(w)).toHaveLength(2)
    expect(chipNames(w)).toContain('Higiene')
  })

  it('brings the chip row back on its own when only the categories failed', async () => {
    // The grid loaded, so there is no "try again" on screen to press.
    vi.useFakeTimers()

    getCategories
      .mockRejectedValueOnce(new Error('Network Error'))
      .mockResolvedValueOnce([{ id: 1, name: 'Higiene' }])

    const w = mountFilters()
    await flushPromises()
    expect(chipNames(w)).toEqual([])

    await vi.advanceTimersByTimeAsync(RETRY_DELAYS_MS[0])
    await flushPromises()

    expect(chipNames(w)).toContain('Higiene')
  })

  it('does not ask again when the first attempt succeeded', async () => {
    // The retry fires on every "try again", including one for page N of the
    // grid; categories that loaded fine must not be refetched each time.
    getCategories.mockResolvedValue([{ id: 1, name: 'Higiene' }])

    const w = mountFilters()
    await flushPromises()

    await (w.vm as unknown as Exposed).retryCategories()

    expect(getCategories).toHaveBeenCalledTimes(1)
  })
})
