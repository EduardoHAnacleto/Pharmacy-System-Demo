import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import api from '@/services/api'
import { usePromotionsStore } from '@/stores/promotions'
import type { ItemPromotion } from '@/types/itemPromotion'

function promotion(id: number, status: ItemPromotion['status'] = 'Active'): ItemPromotion {
  return {
    id,
    name: `Promo ${id}`,
    price: 9.9,
    priceBefore: 19.9,
    imageUrl: `/images/promotions/${id}.png`,
    dateStart: '2026-01-01T00:00:00Z',
    dateEnd: '2026-12-31T00:00:00Z',
    requiresPrescription: false,
    status,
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

const ok = <T>(data: T) => ({ data }) as never

/** An axios-shaped failure whose body is the API's own message. */
const refused = (message: unknown) =>
  Object.assign(new Error('Request failed'), { response: { data: message } })

const update = {
  name: 'x',
  price: 1,
  priceBefore: null,
  dateStart: '2026-01-01',
  dateEnd: '2026-02-01',
  publish: true,
  categoryId: 1,
  productType: 'default',
  requiresPrescription: false,
}

describe('promotions store (admin)', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('loads the list and keeps only the live ones as active', async () => {
    vi.spyOn(api, 'get').mockResolvedValue(ok([promotion(1), promotion(2, 'Draft')]))

    const store = usePromotionsStore()
    await store.loadPromotions()

    expect(store.promotions).toHaveLength(2)
    expect(store.activePromotions.map((p) => p.id)).toEqual([1])
    expect(store.loading).toBe(false)
  })

  it("shows the API's own words when it refuses, and a fallback when it says nothing", async () => {
    // The API answers a refused write with a sentence written for the admin.
    vi.spyOn(api, 'get')
      .mockRejectedValueOnce(refused('Status inválido.'))
      .mockRejectedValueOnce(refused(''))
      .mockRejectedValueOnce('not even an error')

    const store = usePromotionsStore()

    await store.loadPromotions()
    expect(store.error).toBe('Status inválido.')

    // An empty body is no message: the fallback, not axios's "Request failed".
    await store.loadArchived()
    expect(store.error).toBe('Erro ao carregar promoções arquivadas')

    await store.loadPromotions()
    expect(store.error).toBe('Erro ao carregar promoções')
  })

  it('loads the archive and the missing-image count, which may fail quietly', async () => {
    vi.spyOn(api, 'get')
      .mockResolvedValueOnce(ok({ items: [promotion(9, 'Archived')] }))
      .mockResolvedValueOnce(ok({ count: 3 }))
      .mockRejectedValueOnce(new Error('offline'))

    const store = usePromotionsStore()

    await store.loadArchived()
    expect(store.archived.map((p) => p.id)).toEqual([9])

    await store.loadMissingImageCount()
    expect(store.missingImageCount).toBe(3)

    // Advisory only: a failure must not block the admin screen.
    await store.loadMissingImageCount()
    expect(store.missingImageCount).toBe(0)
  })

  it('uploads a new promotion as multipart, leaving out an absent previous price', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue(ok(promotion(5)))

    const store = usePromotionsStore()
    const created = await store.addPromotion({
      ...update,
      image: new File(['x'], 'p.png', { type: 'image/png' }),
    })

    const form = post.mock.calls[0]![1] as FormData

    expect(created).toBe(true)
    expect(store.promotions[0]!.id).toBe(5)
    // Multipart carries no null; an empty field would bind to 0 and fail the range check.
    expect(form.has('priceBefore')).toBe(false)
    expect(form.get('publish')).toBe('true')

    post.mockRejectedValueOnce(refused('Imagem é obrigatória.'))
    expect(
      await store.addPromotion({ ...update, priceBefore: 5, image: new File(['x'], 'p.png') }),
    ).toBe(false)
    expect(store.error).toBe('Imagem é obrigatória.')
  })

  it('edits, archives, reactivates and duplicates in place', async () => {
    const store = usePromotionsStore()
    store.promotions = [promotion(1), promotion(2)]

    vi.spyOn(api, 'put').mockResolvedValueOnce(ok({ ...promotion(1), name: 'Editada' }))
    vi.spyOn(api, 'patch').mockResolvedValueOnce(ok(promotion(2, 'Archived')))
    vi.spyOn(api, 'post')
      .mockResolvedValueOnce(ok(promotion(3)))
      .mockResolvedValueOnce(ok(promotion(4)))

    expect(await store.updatePromotion(1, update)).toBe(true)
    expect(store.promotions.find((p) => p.id === 1)!.name).toBe('Editada')

    // Editing something not in the list still succeeds; there is just nothing to swap.
    vi.spyOn(api, 'put').mockResolvedValueOnce(ok(promotion(99)))
    expect(await store.updatePromotion(99, update)).toBe(true)

    expect(await store.archivePromotion(2)).toBe(true)
    expect(store.promotions.map((p) => p.id)).toEqual([1])

    const window = { dateStart: '2026-12-01', dateEnd: '2026-12-31', publish: true }
    expect(await store.reactivatePromotion(9, window)).toBe(true)
    expect(await store.duplicatePromotion(1, window)).toBe(true)
    expect(store.promotions.map((p) => p.id)).toEqual([4, 3, 1])
  })

  it('replaces an image as multipart with the upload timeout, swapping the row in place', async () => {
    const store = usePromotionsStore()
    store.promotions = [promotion(1), promotion(2)]
    const fresh = { ...promotion(1), imageUrl: '/images/promotions/nova.png' }
    const put = vi.spyOn(api, 'put').mockResolvedValueOnce(ok(fresh))
    const image = new File(['x'], 'nova.png', { type: 'image/png' })

    expect(await store.replaceImage(1, image)).toBe(true)

    const [url, body, config] = put.mock.calls[0]!
    expect(url).toBe('/item-promotions/1/image')
    expect((body as FormData).get('image')).toBe(image)
    // An image on a phone's uplink outlasts the 15 s limit sized for JSON reads.
    expect(config).toMatchObject({ timeout: 120_000 })
    expect(store.promotions.map((p) => p.imageUrl)).toEqual([
      '/images/promotions/nova.png',
      '/images/promotions/2.png',
    ])

    // Not in the list: still a success, nothing to swap.
    put.mockResolvedValueOnce(ok(promotion(99)))
    expect(await store.replaceImage(99, image)).toBe(true)

    put.mockRejectedValueOnce(refused('Formato de imagem inválido. Envie JPEG, PNG ou WebP.'))
    expect(await store.replaceImage(1, image)).toBe(false)
    expect(store.error).toContain('Formato de imagem')

    // A timeout has no message from the API: the shopkeeper reads the fallback,
    // not axios's "timeout of 120000ms exceeded".
    put.mockRejectedValueOnce(new Error('timeout of 120000ms exceeded'))
    expect(await store.replaceImage(1, image)).toBe(false)
    expect(store.error).toBe('Erro ao trocar a imagem')
  })

  it('reports each refused write', async () => {
    const store = usePromotionsStore()
    vi.spyOn(api, 'put').mockRejectedValue(refused('Promoção arquivada não pode ser editada.'))
    vi.spyOn(api, 'patch').mockRejectedValue(refused('Promoção já está arquivada.'))
    vi.spyOn(api, 'post').mockRejectedValue(refused('Data inicial deve ser menor.'))

    const window = { dateStart: '2026-12-31', dateEnd: '2026-12-01', publish: true }

    expect(await store.updatePromotion(1, update)).toBe(false)
    expect(store.error).toContain('arquivada não pode')

    expect(await store.archivePromotion(1)).toBe(false)
    expect(store.error).toContain('já está arquivada')

    expect(await store.reactivatePromotion(1, window)).toBe(false)
    expect(await store.duplicatePromotion(1, window)).toBe(false)
    expect(store.error).toContain('Data inicial')
  })
})
