import { defineStore } from 'pinia'
import i18n from '@/i18n'
import api, { apiError, UPLOAD_TIMEOUT_MS } from '@/services/api'
import type { ItemPromotion, PromotionStatus } from '@/types/itemPromotion'
import type { PagedResult } from '@/types/pagedResult'

/**
 * DTO (POST)
 */
export interface PromotionCreatePayload {
  name: string
  price: number

  /** Optional: null creates an item sold at a single price, with no strikethrough. */
  priceBefore: number | null
  image: File

  dateStart: string
  dateEnd: string

  /** Whether to publish. The concrete status is derived server-side from the window. */
  publish: boolean
  categoryId: number
  productType: string

  /** Whether the item may only be dispensed against a prescription. */
  requiresPrescription: boolean

  // createdByUserId / createdByUserName are not sent: the API derives them from
  // the authenticated caller's token.
}

export interface PromotionUpdatePayload {
  name: string
  price: number
  priceBefore: number | null
  dateStart: string
  dateEnd: string
  publish: boolean
  categoryId: number
  productType: string
  requiresPrescription: boolean
}

export interface ReactivatePayload {
  dateStart: string
  dateEnd: string
  name?: string
  price?: number
  priceBefore?: number
  publish: boolean
}

/**
 * The API's own sentence when it sent one - written for the shopkeeper, in the
 * page's language (see Accept-Language in services/api.ts) - and the given
 * fallback, translated, otherwise.
 *
 * Never the Error's own message. That was axios talking - "Request failed with
 * status code 500", "timeout of 120000ms exceeded" - in English, on a
 * Portuguese admin screen, to someone with no use for a status code.
 */
function describeError(err: unknown, fallbackKey: string): string {
  return apiError(err)?.message ?? i18n.global.t(fallbackKey)
}

export const usePromotionsStore = defineStore('promotions', {
  state: () => ({
    promotions: [] as ItemPromotion[],
    archived: [] as ItemPromotion[],
    missingImageCount: 0,
    loading: false,
    error: null as string | null,
  }),

  getters: {
    activePromotions: (state): ItemPromotion[] =>
      state.promotions.filter((p) => p.status === 'Active'),
  },

  actions: {
    /**
     * ==========================
     * GET PROMOTIONS (ADMIN)
     * ==========================
     */
    async loadPromotions() {
      this.loading = true
      this.error = null
      try {
        const { data } = await api.get<ItemPromotion[]>('/item-promotions/all')
        this.promotions = data
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.loadPromotions')
      } finally {
        this.loading = false
      }
    },

    /**
     * ==========================
     * GET ARCHIVED (the reactivation library)
     * ==========================
     */
    async loadArchived(page = 1, pageSize = 24) {
      this.error = null
      try {
        const { data } = await api.get<PagedResult<ItemPromotion>>('/item-promotions', {
          params: { status: 'Archived' as PromotionStatus, page, pageSize },
        })
        this.archived = data.items
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.loadArchived')
      }
    },

    async loadMissingImageCount() {
      try {
        const { data } = await api.get<{ count: number }>('/item-promotions/missing-images/count')
        this.missingImageCount = data.count
      } catch {
        // Advisory only; a failure here must not block the admin screen.
        this.missingImageCount = 0
      }
    },

    /**
     * ==========================
     * CREATE (multipart/form-data)
     * ==========================
     */
    async addPromotion(payload: PromotionCreatePayload) {
      this.error = null

      const formData = new FormData()

      formData.append('name', payload.name)
      formData.append('price', payload.price.toString())
      // Omitted rather than sent empty: multipart carries no null, and an empty
      // string binds to 0 server-side, which fails the range check.
      if (payload.priceBefore !== null) {
        formData.append('priceBefore', payload.priceBefore.toString())
      }
      formData.append('image', payload.image)

      formData.append('dateStart', payload.dateStart)
      formData.append('dateEnd', payload.dateEnd)

      formData.append('publish', String(payload.publish))
      formData.append('categoryId', payload.categoryId.toString())
      formData.append('productType', payload.productType)
      formData.append('requiresPrescription', String(payload.requiresPrescription))

      try {
        const { data } = await api.post<ItemPromotion>('/item-promotions', formData, {
          headers: { 'Content-Type': 'multipart/form-data' },
          // The client-wide limit is sized for small JSON reads; an image on a
          // phone's uplink can legitimately take longer than that.
          timeout: UPLOAD_TIMEOUT_MS,
        })

        this.promotions.unshift(data)
        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.savePromotion')
        return false
      }
    },

    /**
     * ==========================
     * UPDATE
     * ==========================
     */
    async updatePromotion(id: number, payload: PromotionUpdatePayload) {
      this.error = null
      try {
        const { data } = await api.put<ItemPromotion>(`/item-promotions/${id}`, payload)

        const index = this.promotions.findIndex((p) => p.id === id)
        if (index >= 0) this.promotions[index] = data

        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.updatePromotion')
        return false
      }
    },

    /**
     * ==========================
     * REPLACE IMAGE (multipart/form-data)
     * ==========================
     * Its own request rather than a field of the update: the fields travel as
     * JSON, and an edit that changes only the price should not re-upload a file.
     * Only this promotion moves to the new artwork; others sharing the old one
     * keep it.
     */
    async replaceImage(id: number, image: File) {
      this.error = null

      const formData = new FormData()
      formData.append('image', image)

      try {
        const { data } = await api.put<ItemPromotion>(`/item-promotions/${id}/image`, formData, {
          headers: { 'Content-Type': 'multipart/form-data' },
          timeout: UPLOAD_TIMEOUT_MS,
        })

        const index = this.promotions.findIndex((p) => p.id === id)
        if (index >= 0) this.promotions[index] = data

        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.replaceImage')
        return false
      }
    },

    /**
     * ==========================
     * ARCHIVE
     * ==========================
     * Retires a promotion without destroying it. The old Remove deleted the row
     * and its image file, so a finished campaign could never be run again.
     */
    async archivePromotion(id: number) {
      this.error = null
      try {
        await api.patch<ItemPromotion>(`/item-promotions/${id}/archive`)

        this.promotions = this.promotions.filter((p) => p.id !== id)
        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.archivePromotion')
        return false
      }
    },

    /**
     * ==========================
     * REACTIVATE
     * ==========================
     * Runs an archived promotion again under a new window, reusing its image.
     */
    async reactivatePromotion(id: number, payload: ReactivatePayload) {
      this.error = null
      try {
        const { data } = await api.post<ItemPromotion>(`/item-promotions/${id}/reactivate`, payload)

        this.promotions.unshift(data)
        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.reactivatePromotion')
        return false
      }
    },

    /**
     * ==========================
     * DUPLICATE
     * ==========================
     * Copies a live promotion into a new one under a new window, reusing the
     * image. The same server-side operation as reactivate — cloning with a new
     * window — reached under the name an operator looks for when copying
     * something that is still running.
     */
    async duplicatePromotion(id: number, payload: ReactivatePayload) {
      this.error = null
      try {
        const { data } = await api.post<ItemPromotion>(`/item-promotions/${id}/duplicate`, payload)

        this.promotions.unshift(data)
        return true
      } catch (err: unknown) {
        this.error = describeError(err, 'errors.duplicatePromotion')
        return false
      }
    },
  },
})
