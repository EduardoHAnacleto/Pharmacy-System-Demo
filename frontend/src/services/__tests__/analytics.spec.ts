import { afterEach, describe, expect, it, vi } from 'vitest'
import { API_ROOT } from '@/services/api'
import { flush, installUnloadFlush, track } from '@/services/analytics'

describe('analytics transport', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  it('posts batches as plain text, in a request that outlives the page', async () => {
    // As application/json every batch cost an OPTIONS round trip to the origin
    // once the storefront moved to Pages and the API to its own host. And sent
    // through axios, a batch in flight as the visitor left was aborted with the
    // page: it had already left the queue the unload beacon sends.
    const send = vi.fn().mockResolvedValue({ ok: true, status: 202 })
    vi.stubGlobal('fetch', send)

    track('cart_view')
    await flush()

    expect(send).toHaveBeenCalledTimes(1)

    const [url, init] = send.mock.calls[0]! as [string, RequestInit]
    expect(url).toBe(`${API_ROOT}/analytics/events`)
    expect(init).toMatchObject({ method: 'POST', keepalive: true, credentials: 'omit' })
    expect((init.headers as Record<string, string>)['Content-Type']).toMatch(/^text\/plain/)
    expect(JSON.parse(init.body as string).events[0].eventType).toBe('cart_view')
  })

  it('beacons the last batch as plain text, to the configured API', () => {
    // sendBeacon refuses a cross-origin application/json body outright, and the
    // batch it carries - flushed as the page closes - is usually the WhatsApp
    // handoff.
    const sendBeacon = vi.fn().mockReturnValue(true)
    Object.defineProperty(navigator, 'sendBeacon', { value: sendBeacon, configurable: true })

    installUnloadFlush()
    track('whatsapp_click')
    window.dispatchEvent(new Event('pagehide'))

    expect(sendBeacon).toHaveBeenCalledTimes(1)

    const [url, blob] = sendBeacon.mock.calls[0]!
    expect(url).toBe(`${API_ROOT}/analytics/events`)
    expect((blob as Blob).type).toMatch(/^text\/plain/)
  })
})
