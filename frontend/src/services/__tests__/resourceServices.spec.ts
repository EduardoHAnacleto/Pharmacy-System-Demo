import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import api, { UPLOAD_TIMEOUT_MS } from '@/services/api'
import {
  createCategory,
  deleteCategory,
  getActivePromotionsPaged,
  getAdminCategories,
  getCategories,
  renameCategory,
} from '@/services/itemPromotionService'
import {
  defaultRange,
  downloadExport,
  getAlerts,
  getFunnel,
  getPromotionPerformance,
  getSales,
  listExportDatasets,
} from '@/services/insightsService'
import { getStoreSettings, updateStoreSettings } from '@/services/storeSettingsService'
import { getHolidays } from '@/services/holidayService'
import { uploadImage } from '@/services/mediaService'

function ok<T>(data: T, status = 200) {
  return { data, status } as never
}

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('itemPromotionService', () => {
  it('sends only the filters that are set, so an unfiltered URL stays cacheable', async () => {
    // Cloudflare keys its cache on the full URL: "filter.search=" would be a
    // different entry from no search at all.
    const get = vi
      .spyOn(api, 'get')
      .mockResolvedValue(ok({ items: [], page: 1, pageSize: 12, totalItems: 0, hasMore: false }))

    await getActivePromotionsPaged(1, 12)
    expect(get.mock.calls[0]![1]!.params).toEqual({
      page: 1,
      pageSize: 12,
      timeZone: expect.any(String),
    })

    await getActivePromotionsPaged(2, 12, {
      search: '  dipirona ',
      categoryId: 3,
      minPrice: 0,
      maxPrice: 50,
      sort: 'priceAsc',
    })

    expect(get.mock.calls[1]![1]!.params).toMatchObject({
      'filter.search': 'dipirona',
      'filter.categoryId': 3,
      'filter.minPrice': 0,
      'filter.maxPrice': 50,
      'filter.sort': 'priceAsc',
    })

    // "Ending soon" is the default; sending it would split the cache.
    await getActivePromotionsPaged(1, 12, { sort: 'endingSoon', search: '   ' })
    expect(get.mock.calls[2]![1]!.params).not.toHaveProperty('filter.sort')
    expect(get.mock.calls[2]![1]!.params).not.toHaveProperty('filter.search')
  })

  it('treats a 204 or an empty body as an empty page', async () => {
    vi.spyOn(api, 'get').mockResolvedValueOnce(ok(null, 204)).mockResolvedValueOnce(ok(null))

    expect(await getActivePromotionsPaged(3, 12)).toEqual({
      items: [],
      page: 3,
      pageSize: 12,
      totalItems: 0,
      hasMore: false,
    })
    expect((await getActivePromotionsPaged(1, 12)).items).toEqual([])
  })

  it("reads the admin's categories from its own endpoint, past the storefront's cache", async () => {
    const get = vi
      .spyOn(api, 'get')
      .mockResolvedValueOnce(ok([{ id: 1, name: 'Higiene' }]))
      .mockResolvedValueOnce(ok(null))

    expect(await getAdminCategories()).toEqual([{ id: 1, name: 'Higiene' }])
    expect(await getAdminCategories()).toEqual([])
    expect(get).toHaveBeenCalledWith('/categories')
  })

  it('reads and maintains categories', async () => {
    vi.spyOn(api, 'get')
      .mockResolvedValueOnce(ok([{ id: 1, name: 'Higiene' }]))
      .mockResolvedValueOnce(ok(null))
    const post = vi.spyOn(api, 'post').mockResolvedValue(ok({ id: 2, name: 'Nova' }))
    const put = vi.spyOn(api, 'put').mockResolvedValue(ok({ id: 2, name: 'Renomeada' }))
    const del = vi.spyOn(api, 'delete').mockResolvedValue(ok(null, 204))

    expect(await getCategories()).toEqual([{ id: 1, name: 'Higiene' }])
    expect(await getCategories()).toEqual([])
    expect(await createCategory('Nova')).toEqual({ id: 2, name: 'Nova' })
    expect(await renameCategory(2, 'Renomeada')).toEqual({ id: 2, name: 'Renomeada' })
    await deleteCategory(2)

    expect(post).toHaveBeenCalledWith('/categories', { name: 'Nova' })
    expect(put).toHaveBeenCalledWith('/categories/2', { name: 'Renomeada' })
    expect(del).toHaveBeenCalledWith('/categories/2')
  })
})

describe('insightsService', () => {
  it('defaults to the last thirty days', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-11-27T12:00:00Z'))

    expect(defaultRange()).toEqual({ from: '2026-10-28', to: '2026-11-27' })

    vi.useRealTimers()
  })

  it('reads every report for the chosen range', async () => {
    const range = { from: '2026-11-01', to: '2026-11-27' }
    const get = vi
      .spyOn(api, 'get')
      .mockResolvedValueOnce(ok({ visits: 1 }))
      .mockResolvedValueOnce(ok([{ promotionId: 1 }]))
      .mockResolvedValueOnce(ok({ orders: 2 }))
      .mockResolvedValueOnce(ok([{ kind: 'expiring' }]))
      .mockResolvedValueOnce(ok(['orders']))

    expect(await getFunnel(range)).toEqual({ visits: 1 })
    expect(await getPromotionPerformance(range)).toEqual([{ promotionId: 1 }])
    expect(await getSales(range)).toEqual({ orders: 2 })
    expect(await getAlerts()).toEqual([{ kind: 'expiring' }])
    expect(await listExportDatasets()).toEqual(['orders'])

    expect(get).toHaveBeenNthCalledWith(2, '/analytics/promotions', {
      params: { ...range, limit: 50 },
    })
  })

  it('downloads an export through the authenticated client, then lets go of the blob', async () => {
    // A plain link would not carry the bearer token the endpoint requires.
    vi.spyOn(api, 'get').mockResolvedValue(ok(new Blob(['a,b'])))
    const createObjectURL = vi.fn(() => 'blob:export')
    const revokeObjectURL = vi.fn()
    vi.stubGlobal('URL', { ...URL, createObjectURL, revokeObjectURL })

    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})

    await downloadExport('orders', { from: '2026-11-01', to: '2026-11-27' })

    expect(click).toHaveBeenCalledTimes(1)
    expect(revokeObjectURL).toHaveBeenCalledWith('blob:export')
  })
})

describe('storeSettingsService', () => {
  it('reads and saves the settings', async () => {
    vi.spyOn(api, 'get').mockResolvedValue(ok({ storeName: 'Loja' }))
    const put = vi.spyOn(api, 'put').mockResolvedValue(ok({ storeName: 'Nova' }))

    expect(await getStoreSettings()).toEqual({ storeName: 'Loja' })
    expect(await updateStoreSettings({ storeName: 'Nova' } as never)).toEqual({ storeName: 'Nova' })
    expect(put).toHaveBeenCalledWith('/store-settings', { storeName: 'Nova' })
  })
})

describe('mediaService', () => {
  it('sends the picture as a form, with the upload timeout, and returns its asset', async () => {
    const post = vi
      .spyOn(api, 'post')
      .mockResolvedValue(ok({ id: 9, url: '/images/promotions/a.webp' }))
    const file = new File(['x'], 'topo.webp', { type: 'image/webp' })

    expect(await uploadImage(file)).toEqual({ id: 9, url: '/images/promotions/a.webp' })

    const [url, body, config] = post.mock.calls[0]!
    expect(url).toBe('/item-promotions/media-assets')
    expect((body as FormData).get('image')).toBe(file)
    expect(config).toMatchObject({ timeout: UPLOAD_TIMEOUT_MS })
  })
})

describe('holidayService', () => {
  beforeEach(() => {
    vi.stubGlobal('fetch', vi.fn())
  })

  it("asks for the shop's own country, normalised", async () => {
    vi.mocked(fetch).mockResolvedValue(new Response(JSON.stringify([{ date: '2026-02-06' }])))

    expect(await getHolidays(2026, ' nz ')).toEqual([{ date: '2026-02-06' }])
    expect(fetch).toHaveBeenCalledWith('https://date.nager.at/api/v3/PublicHolidays/2026/NZ')
  })

  it('refuses a country code that is not two letters, without a request', async () => {
    await expect(getHolidays(2026, 'Brasil')).rejects.toThrow()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('reports a failed lookup as an error', async () => {
    vi.mocked(fetch).mockResolvedValue(new Response('nope', { status: 500 }))

    await expect(getHolidays(2026, 'BR')).rejects.toThrow('Erro ao buscar feriados')
  })
})
