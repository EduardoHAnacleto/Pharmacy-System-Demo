import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

/**
 * The batching queue. The module keeps its queue, timer and "seen" set at
 * module level, so each test imports a fresh copy.
 */
async function freshAnalytics() {
  vi.resetModules()
  const post = vi.fn().mockResolvedValue({ ok: true, status: 202 })
  vi.stubGlobal('fetch', post)
  const analytics = await import('@/services/analytics')

  return { analytics, post }
}

const eventsIn = (post: ReturnType<typeof vi.fn>, call = 0) =>
  JSON.parse((post.mock.calls[call]![1] as RequestInit).body as string).events as {
    eventType: string
  }[]

describe('analytics queue', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    sessionStorage.clear()
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  it('counts a promotion seen twice in one visit once', async () => {
    const { analytics, post } = await freshAnalytics()

    analytics.trackPromotionView(7)
    analytics.trackPromotionView(7)
    await vi.advanceTimersByTimeAsync(5000)

    expect(eventsIn(post)).toHaveLength(1)
  })

  it('sends after five quiet seconds, or at once on the tenth event', async () => {
    // A scrolling grid would otherwise cost one request per card.
    const { analytics, post } = await freshAnalytics()

    analytics.track('cart_view')
    expect(post).not.toHaveBeenCalled()
    await vi.advanceTimersByTimeAsync(5000)
    expect(eventsIn(post, 0)).toHaveLength(1)

    for (let i = 0; i < 10; i++) analytics.track('add_to_cart', i)
    await vi.advanceTimersByTimeAsync(0)
    expect(eventsIn(post, 1)).toHaveLength(10)
  })

  it('does nothing when there is nothing to send, and drops a batch that fails', async () => {
    const { analytics, post } = await freshAnalytics()

    await analytics.flush()
    expect(post).not.toHaveBeenCalled()

    post.mockRejectedValueOnce(new Error('offline'))
    analytics.track('cart_view')
    // Flushed by hand while a timer is pending: the timer must not send it twice.
    await analytics.flush()
    await vi.advanceTimersByTimeAsync(5000)

    expect(post).toHaveBeenCalledTimes(1)
  })

  it('never breaks the storefront when sessionStorage is unavailable', async () => {
    const { analytics, post } = await freshAnalytics()
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('private mode')
    })

    expect(() => analytics.track('cart_view')).not.toThrow()
    await vi.advanceTimersByTimeAsync(5000)

    expect(post).not.toHaveBeenCalled()
  })

  it('beacons only when there is something queued, and shrugs off a beacon that throws', async () => {
    const { analytics } = await freshAnalytics()
    const sendBeacon = vi.fn(() => {
      throw new Error('blocked')
    })
    Object.defineProperty(navigator, 'sendBeacon', { value: sendBeacon, configurable: true })

    analytics.installUnloadFlush()
    window.dispatchEvent(new Event('pagehide'))
    expect(sendBeacon).not.toHaveBeenCalled()

    analytics.track('whatsapp_click')
    expect(() => window.dispatchEvent(new Event('pagehide'))).not.toThrow()
    expect(sendBeacon).toHaveBeenCalledTimes(1)
  })
})
