import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import i18n from '@/i18n'

vi.mock('@/services/itemPromotionService', () => ({
  getCategories: () => Promise.resolve([{ id: 3, name: 'Higiene' }]),
}))

const { default: PromotionFilters } = await import('@/components/PromotionFilters.vue')

/** The last item. Array.prototype.at is past this project's TypeScript target. */
const last = <T>(items: T[]): T | undefined => items[items.length - 1]

describe('PromotionFilters behaviour', () => {
  let wrapper: VueWrapper

  beforeEach(async () => {
    vi.useFakeTimers()
    wrapper = mount(PromotionFilters, { global: { plugins: [i18n] }, attachTo: document.body })
    await flushPromises()
  })

  afterEach(() => {
    wrapper.unmount()
    vi.useRealTimers()
  })

  const emitted = () =>
    (wrapper.emitted('change') ?? []).map((args) => args[0] as Record<string, unknown>)

  it('applies a category tap at once', async () => {
    await wrapper.findAll('.chip')[1]!.trigger('click')

    expect(last(emitted())).toMatchObject({ categoryId: 3 })
  })

  it('waits for a pause in typing before searching, and searches once', async () => {
    await wrapper.find('#filter-search').setValue('dip')
    await wrapper.find('#filter-search').setValue('dipirona')
    expect(emitted()).toHaveLength(0)

    await vi.advanceTimersByTimeAsync(400)

    expect(emitted()).toHaveLength(1)
    expect(emitted()[0]).toMatchObject({ search: 'dipirona' })
  })

  it('reads empty or unparseable price boxes as no bound', async () => {
    await wrapper.find('#filter-min').setValue('5')
    await wrapper.find('#filter-max').setValue('')
    await vi.advanceTimersByTimeAsync(400)

    expect(last(emitted())).toMatchObject({ minPrice: 5, maxPrice: null })
  })

  it('applies a sort choice at once, and clearing restores everything', async () => {
    await wrapper.find('#filter-sort').setValue('priceAsc')
    expect(last(emitted())).toMatchObject({ sort: 'priceAsc' })

    const details = wrapper.find('details').element as HTMLDetailsElement
    details.open = true

    await wrapper
      .findAll('button')
      .find((b) => b.text() === 'Limpar')!
      .trigger('click')

    expect(last(emitted())).toMatchObject({
      search: '',
      categoryId: null,
      minPrice: null,
      maxPrice: null,
      sort: 'endingSoon',
    })
    // Left open and empty, the disclosure invites a look for the filter just cleared.
    expect(details.open).toBe(false)
  })

  it('submitting the search applies it without waiting', async () => {
    await wrapper.find('#filter-search').setValue('omeprazol')
    await wrapper.find('form').trigger('submit')

    expect(last(emitted())).toMatchObject({ search: 'omeprazol' })

    await vi.advanceTimersByTimeAsync(400)
    expect(emitted()).toHaveLength(1)
  })
})
