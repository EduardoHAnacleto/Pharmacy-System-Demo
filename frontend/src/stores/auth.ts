import { defineStore } from 'pinia'
import axios from 'axios'
import i18n from '@/i18n'
import api from '@/services/api'
import type { AuthResult } from '@/types/auth'

/**
 * Sent with the three calls that read or write the HttpOnly refresh cookie.
 *
 * The client sends no cookies by default (see api.ts). These must, and across
 * origins a browser also drops the Set-Cookie of a login response unless the
 * request was credentialed - so without this, login would succeed and the very
 * next page load would find no session to restore.
 */
const WITH_REFRESH_COOKIE = { withCredentials: true } as const

/**
 * Whether this browser held a session - a flag, never the token.
 *
 * The refresh cookie is HttpOnly, so the page cannot see whether there is one.
 * Asking the API on every load would cost each anonymous visitor a refused
 * round trip; this flag lets start-up ask only where someone signed in before.
 */
const SESSION_HINT_KEY = 'auth-session'

function rememberSession(held: boolean) {
  try {
    if (held) localStorage.setItem(SESSION_HINT_KEY, '1')
    else localStorage.removeItem(SESSION_HINT_KEY)
  } catch {
    // Storage can be blocked; the session then lasts until a reload, as before.
  }
}

function heldSession(): boolean {
  try {
    return localStorage.getItem(SESSION_HINT_KEY) === '1'
  } catch {
    return false
  }
}

/**
 * The refresh under way, shared by everyone who asks meanwhile.
 *
 * Start-up and the router guard can both ask at once on a reload of an admin
 * page, and the refresh token rotates: a second exchange of the same cookie
 * would be refused, and end the session the first had just recovered.
 */
let refreshing: Promise<boolean> | null = null

/**
 * Authentication state.
 *
 * The access token lives in memory only. Persisting it to localStorage would
 * expose it to any injected script, and it is not needed there: the refresh
 * token is held in an HttpOnly cookie the browser sends automatically, so a
 * page reload can recover the session via `restore()`.
 */
export const useAuthStore = defineStore('auth', {
  state: () => ({
    accessToken: null as string | null,
    username: null as string | null,
    role: null as string | null,
    /** True while an initial restore() is still in flight. */
    initialising: true,
  }),

  getters: {
    isAuthenticated: (state): boolean => state.accessToken !== null,
    isAdmin: (state): boolean => state.role === 'Admin',
  },

  actions: {
    apply(result: AuthResult) {
      this.accessToken = result.accessToken
      this.username = result.username
      this.role = result.role
      rememberSession(true)
    },

    clear() {
      this.accessToken = null
      this.username = null
      this.role = null
      rememberSession(false)
    },

    /**
     * Exchanges credentials for a session.
     * @returns an error message, or null on success.
     */
    async login(username: string, password: string): Promise<string | null> {
      try {
        const { data } = await api.post<AuthResult>(
          '/auth/login',
          { username, password },
          WITH_REFRESH_COOKIE,
        )
        this.apply(data)
        return null
      } catch (err: unknown) {
        this.clear()

        if (axios.isAxiosError(err)) {
          if (err.response?.status === 429) {
            return i18n.global.t('auth.tooManyAttempts')
          }
          if (err.response?.status === 401) {
            return i18n.global.t('auth.failed')
          }
        }

        return i18n.global.t('auth.unavailable')
      }
    },

    /**
     * Trades the refresh cookie for a new access token.
     * @returns true when a session was recovered.
     */
    refresh(): Promise<boolean> {
      // Cleared in a .finally() of its own rather than inside the exchange: a
      // reaction always runs after this assignment, even if the call fails at once.
      refreshing ??= (async () => {
        try {
          const { data } = await api.post<AuthResult>('/auth/refresh', null, WITH_REFRESH_COOKIE)
          this.apply(data)
          return true
        } catch {
          this.clear()
          return false
        }
      })().finally(() => {
        refreshing = null
      })

      return refreshing
    },

    /** Recovers a session on page load. Safe to call when not logged in. */
    async restore(): Promise<boolean> {
      try {
        return await this.refresh()
      } finally {
        this.initialising = false
      }
    },

    /**
     * Recovers the session at start-up, where this browser held one.
     *
     * Before this, only the admin's route guard restored a session, so after a
     * reload the storefront's navbar offered "Log in" to a signed-in admin, and
     * that led to the sign-in form - another sign-in, against a rate-limited
     * endpoint - although the refresh cookie was still good.
     */
    async resume(): Promise<boolean> {
      if (heldSession()) return this.restore()

      this.initialising = false
      return false
    },

    async logout() {
      try {
        await api.post('/auth/logout', null, WITH_REFRESH_COOKIE)
      } catch {
        // Revoking server-side is best effort; the local session goes either way.
      } finally {
        this.clear()
      }
    },
  },
})
