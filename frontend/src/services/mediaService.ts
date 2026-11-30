import api, { UPLOAD_TIMEOUT_MS } from '@/services/api'

/** An image in the shop's media library, as the API describes it. */
export interface MediaAsset {
  id: number
  /** Where a browser fetches it: the bucket's domain in production, relative locally. */
  url: string
  mimeType: string
  byteSize: number
  isMissing: boolean
  createdAt: string
}

/**
 * Adds an image to the library, attached to nothing, and returns where it is.
 *
 * For pictures that are not a promotion's, such as the hero's: the caller puts
 * the URL in its own field, and the field is saved with the rest of its form.
 * The same bytes sent twice come back as the asset that already holds them.
 */
export async function uploadImage(image: File): Promise<MediaAsset> {
  const formData = new FormData()
  formData.append('image', image)

  const { data } = await api.post<MediaAsset>('/item-promotions/media-assets', formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
    // The client-wide limit is sized for small JSON reads, not a phone's photo.
    timeout: UPLOAD_TIMEOUT_MS,
  })

  return data
}
