import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AxiosError } from 'axios'
import { createPinia, setActivePinia } from 'pinia'
import api from '@/services/api'
import { useAuthStore } from '@/stores/auth'

const session = {
  accessToken: 'token',
  expiresAtUtc: '2026-12-01T00:00:00Z',
  username: 'admin',
  role: 'Admin',
}

function httpError(status: number) {
  return new AxiosError('failed', 'ERR_BAD_REQUEST', undefined, undefined, {
    status,
    data: {},
    statusText: '',
    headers: {},
    config: {} as never,
  })
}

describe('auth store', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('keeps the session in memory after a login, sending the cookie along', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: session } as never)

    const auth = useAuthStore()

    expect(await auth.login('admin', 'secret')).toBeNull()
    expect(auth.isAuthenticated).toBe(true)
    expect(auth.isAdmin).toBe(true)

    // Cross-origin, the browser drops the refresh cookie of an uncredentialed login.
    expect(post).toHaveBeenCalledWith(
      '/auth/login',
      { username: 'admin', password: 'secret' },
      { withCredentials: true },
    )
  })

  it.each([
    [429, 'Muitas tentativas'],
    [401, 'Usuário ou senha incorretos.'],
    [500, 'Não foi possível entrar'],
  ])('explains a refused login (%i) in words the admin can act on', async (status, message) => {
    vi.spyOn(api, 'post').mockRejectedValue(httpError(status))

    const auth = useAuthStore()

    expect(await auth.login('admin', 'wrong')).toContain(message)
    expect(auth.isAuthenticated).toBe(false)
  })

  it('treats a non-HTTP failure as a generic one', async () => {
    vi.spyOn(api, 'post').mockRejectedValue(new TypeError('network'))

    expect(await useAuthStore().login('admin', 'x')).toBe(
      'Não foi possível entrar. Tente novamente.',
    )
  })

  it('restores a session from the refresh cookie on a reload, or forgets it', async () => {
    vi.spyOn(api, 'post')
      .mockResolvedValueOnce({ data: session } as never)
      .mockRejectedValueOnce(httpError(401))

    const auth = useAuthStore()
    expect(auth.initialising).toBe(true)

    expect(await auth.restore()).toBe(true)
    expect(auth.initialising).toBe(false)
    expect(auth.username).toBe('admin')

    expect(await auth.refresh()).toBe(false)
    expect(auth.isAuthenticated).toBe(false)
  })

  it('resumes at start-up only where this browser held a session', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: session } as never)

    // An anonymous visitor: no round trip, and nothing left waiting.
    const visitor = useAuthStore()
    expect(await visitor.resume()).toBe(false)
    expect(visitor.initialising).toBe(false)
    expect(post).not.toHaveBeenCalled()

    // After a sign-in, a reload (a fresh store) recovers the session at start-up.
    await visitor.login('admin', 'secret')
    expect(localStorage.getItem('auth-session')).toBe('1')
    expect(JSON.stringify(localStorage)).not.toContain('token')

    setActivePinia(createPinia())
    const reloaded = useAuthStore()
    expect(await reloaded.resume()).toBe(true)
    expect(reloaded.isAdmin).toBe(true)
    expect(post).toHaveBeenLastCalledWith('/auth/refresh', null, { withCredentials: true })

    // A logout forgets it, so the next start-up asks nothing.
    await reloaded.logout()
    expect(localStorage.getItem('auth-session')).toBeNull()
  })

  it('forgets the session when the cookie is no longer good', async () => {
    localStorage.setItem('auth-session', '1')
    vi.spyOn(api, 'post').mockRejectedValue(httpError(401))

    const auth = useAuthStore()
    expect(await auth.resume()).toBe(false)
    expect(auth.initialising).toBe(false)
    expect(localStorage.getItem('auth-session')).toBeNull()
  })

  it('spends the refresh cookie once when start-up and the router ask together', async () => {
    let answer: (value: unknown) => void = () => {}
    const post = vi
      .spyOn(api, 'post')
      .mockReturnValue(new Promise((resolve) => (answer = resolve)) as never)
    localStorage.setItem('auth-session', '1')

    const auth = useAuthStore()
    const atStartUp = auth.resume()
    const fromGuard = auth.restore()
    answer({ data: session })

    expect(await atStartUp).toBe(true)
    expect(await fromGuard).toBe(true)
    expect(post).toHaveBeenCalledTimes(1)

    // Once settled, a later refresh is a new exchange.
    post.mockResolvedValue({ data: session } as never)
    await auth.refresh()
    expect(post).toHaveBeenCalledTimes(2)
  })

  it('works on when storage is blocked', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(api, 'post').mockResolvedValue({ data: session } as never)

    const auth = useAuthStore()
    expect(await auth.resume()).toBe(false)
    expect(await auth.login('admin', 'secret')).toBeNull()
    expect(auth.isAuthenticated).toBe(true)
  })

  it('logs out locally even when the server cannot be told', async () => {
    const auth = useAuthStore()
    auth.apply(session)

    vi.spyOn(api, 'post').mockRejectedValueOnce(new Error('offline'))
    await auth.logout()
    expect(auth.isAuthenticated).toBe(false)

    auth.apply(session)
    vi.spyOn(api, 'post').mockResolvedValueOnce({ data: null } as never)
    await auth.logout()
    expect(auth.accessToken).toBeNull()
    expect(auth.role).toBeNull()
  })
})
