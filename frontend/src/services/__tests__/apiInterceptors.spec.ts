import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AxiosError, type AxiosAdapter, type InternalAxiosRequestConfig } from 'axios'
import { createPinia, setActivePinia } from 'pinia'
import api from '@/services/api'
import { useAuthStore } from '@/stores/auth'

/**
 * The shared client's two interceptors: the bearer token on the way out, one
 * refresh-and-retry on a 401 on the way back.
 */
const originalAdapter = api.defaults.adapter

function respond(config: InternalAxiosRequestConfig, status: number, data: unknown = {}) {
  const response = { data, status, statusText: '', headers: {}, config }

  if (status >= 400) {
    return Promise.reject(
      new AxiosError(
        `Request failed with status code ${status}`,
        'ERR_BAD_REQUEST',
        config,
        null,
        response,
      ),
    )
  }

  return Promise.resolve(response)
}

describe('api interceptors', () => {
  let seen: InternalAxiosRequestConfig[]

  beforeEach(() => {
    setActivePinia(createPinia())
    seen = []
  })

  afterEach(() => {
    api.defaults.adapter = originalAdapter
    vi.restoreAllMocks()
  })

  function adapter(handle: (config: InternalAxiosRequestConfig, call: number) => Promise<unknown>) {
    api.defaults.adapter = ((config: InternalAxiosRequestConfig) => {
      seen.push(config)
      return handle(config, seen.length)
    }) as AxiosAdapter
  }

  it('attaches the access token when there is one, and nothing when there is not', async () => {
    adapter((config) => respond(config, 200))

    await api.get('/store-settings')

    useAuthStore().accessToken = 'abc'
    await api.get('/categories')

    expect(seen[0]!.headers.Authorization).toBeUndefined()
    expect(seen[1]!.headers.Authorization).toBe('Bearer abc')
  })

  it('refreshes once on a 401 and replays the request with the new token', async () => {
    const auth = useAuthStore()
    auth.accessToken = 'expired'

    vi.spyOn(auth, 'refresh').mockImplementation(async () => {
      auth.accessToken = 'fresh'
      return true
    })

    adapter((config, call) => respond(config, call === 1 ? 401 : 200, { ok: true }))

    const { data } = await api.get('/categories')

    expect(data).toEqual({ ok: true })
    expect(auth.refresh).toHaveBeenCalledTimes(1)
    expect(seen[1]!.headers.Authorization).toBe('Bearer fresh')
  })

  it('shares one refresh between requests that fail together', async () => {
    // Refresh tokens rotate: two refreshes would spend the cookie twice and
    // the second would log the admin out.
    const auth = useAuthStore()
    let release: (value: boolean) => void = () => {}

    vi.spyOn(auth, 'refresh').mockReturnValue(new Promise((resolve) => (release = resolve)))

    const failedOnce = new Set<string>()
    adapter((config) => {
      if (!failedOnce.has(config.url!)) {
        failedOnce.add(config.url!)
        return respond(config, 401)
      }
      return respond(config, 200)
    })

    const both = Promise.all([api.get('/a'), api.get('/b')])
    await vi.waitFor(() => expect(auth.refresh).toHaveBeenCalled())
    release(true)
    await both

    expect(auth.refresh).toHaveBeenCalledTimes(1)
  })

  it('gives up when the refresh fails', async () => {
    const auth = useAuthStore()
    vi.spyOn(auth, 'refresh').mockResolvedValue(false)

    adapter((config) => respond(config, 401))

    await expect(api.get('/categories')).rejects.toMatchObject({ response: { status: 401 } })
    expect(seen).toHaveLength(1)
  })

  it('never tries to refresh its way out of a failed login or refresh', async () => {
    // Refreshing in answer to a failed refresh is a loop.
    const auth = useAuthStore()
    const refresh = vi.spyOn(auth, 'refresh')

    adapter((config) => respond(config, 401))

    await expect(api.post('/auth/login', {})).rejects.toBeDefined()
    expect(refresh).not.toHaveBeenCalled()
  })

  it('passes other errors straight through', async () => {
    adapter((config) => respond(config, 500))

    await expect(api.get('/categories')).rejects.toMatchObject({ response: { status: 500 } })
  })
})
