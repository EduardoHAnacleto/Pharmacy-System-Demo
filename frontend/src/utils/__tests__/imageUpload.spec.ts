import { describe, expect, it } from 'vitest'
import { MAX_IMAGE_BYTES, megabytes } from '@/utils/imageUpload'

describe('image upload size', () => {
  it('matches the API default of 5 MB', () => {
    expect(MAX_IMAGE_BYTES).toBe(5_242_880)
  })

  it('rounds up, so one byte over the limit never reads as the limit', () => {
    expect(megabytes(MAX_IMAGE_BYTES, 'pt-BR')).toBe('5')
    expect(megabytes(MAX_IMAGE_BYTES + 1, 'pt-BR')).toBe('5,1')
    expect(megabytes(12.34 * 1024 * 1024, 'pt-BR')).toBe('12,4')
    expect(megabytes(7.3 * 1024 * 1024, 'en-NZ')).toBe('7.3')
  })
})
