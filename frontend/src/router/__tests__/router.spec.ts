import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/auth'

const { default: router } = await import('@/router')

describe('router', () => {
  beforeEach(async () => {
    setActivePinia(createPinia())
    await router.push('/')
  })

  it('lets anyone into the storefront pages', async () => {
    await router.push('/about')

    expect(router.currentRoute.value.name).toBe('about')
  })

  it("still answers /privacy, the about page's old address, with that page", async () => {
    // Links to the privacy page went out before it said who the shop is.
    await router.push('/privacy')

    expect(router.currentRoute.value.path).toBe('/privacy')
    expect(router.currentRoute.value.name).toBe('about')
  })

  it('sends an anonymous visitor to the login, remembering where they were going', async () => {
    const auth = useAuthStore()
    // A hard reload: the session is tried from the refresh cookie first.
    const restore = vi.spyOn(auth, 'restore').mockResolvedValue(false)

    await router.push('/admin/insights')

    expect(restore).toHaveBeenCalled()
    expect(router.currentRoute.value.path).toBe('/login')
    expect(router.currentRoute.value.query.redirect).toBe('/admin/insights')
  })

  it('lets an admin through, and keeps out a signed-in user who is not one', async () => {
    const auth = useAuthStore()

    auth.apply({ accessToken: 't', expiresAtUtc: '', username: 'admin', role: 'Admin' })
    await router.push('/admin/settings')
    expect(router.currentRoute.value.path).toBe('/admin/settings')

    await router.push('/')
    auth.apply({ accessToken: 't', expiresAtUtc: '', username: 'clerk', role: 'Staff' })
    await router.push('/admin')
    expect(router.currentRoute.value.path).toBe('/login')
  })

  it('sends an unknown address to the storefront rather than a blank page', async () => {
    await router.push('/does/not/exist')

    expect(router.currentRoute.value.path).toBe('/')
  })

  it('resolves every lazy page', async () => {
    for (const path of ['/cart', '/checkout', '/login', '/contact']) {
      await router.push(path)
      expect(router.currentRoute.value.path).toBe(path)
    }
  })
})
