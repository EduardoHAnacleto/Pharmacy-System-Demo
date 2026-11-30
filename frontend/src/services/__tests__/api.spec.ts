import { describe, expect, it } from 'vitest'
import api, { API_ROOT, REQUEST_TIMEOUT_MS, UPLOAD_TIMEOUT_MS } from '@/services/api'

describe('api client', () => {
  it('gives up on a request instead of waiting on the network', () => {
    // With the API container stopped, nginx held each request 20-35 s before
    // answering 502 and the grid sat on "Carregando produtos..." throughout.
    // The client's own bound is what gets the visitor an error and a retry.
    expect(api.defaults.timeout).toBe(REQUEST_TIMEOUT_MS)
    expect(REQUEST_TIMEOUT_MS).toBeLessThanOrEqual(15_000)
    expect(UPLOAD_TIMEOUT_MS).toBeGreaterThan(REQUEST_TIMEOUT_MS)
  })

  it('sends no cookies unless a request asks for them', () => {
    // Public reads are cached at the edge with Access-Control-Allow-Origin: *,
    // which a browser rejects for a credentialed request. Only /auth/* opts in.
    expect(api.defaults.withCredentials).toBe(false)
  })

  it('stays on the same origin when no API origin is configured', () => {
    // The all-in-one image and `npm run dev` both proxy /api themselves.
    expect(API_ROOT).toBe('/api/v1')
  })
})
