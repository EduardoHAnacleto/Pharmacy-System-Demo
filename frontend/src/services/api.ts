import axios, { AxiosError, type InternalAxiosRequestConfig } from 'axios'
import i18n from '@/i18n'

/**
 * Origin of the API, without a trailing slash; empty means "this origin".
 *
 * Empty for the all-in-one image (nginx proxies /api) and for `npm run dev`
 * (Vite proxies it). Set at build time for Cloudflare Pages, where the SPA is
 * served from the edge and the API from the EC2 host behind its own hostname.
 */
export const API_ORIGIN = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')

/** The versioned API root every request is relative to. */
export const API_ROOT = `${API_ORIGIN}/api/v1`

/**
 * How long a request may take before the storefront gives up on it.
 *
 * There was no limit, so the wait was whatever the network decided. With the
 * API container stopped, nginx held each request 20-35 s before answering 502,
 * and the visitor watched "Carregando produtos..." the whole time. A bound on
 * this side holds whatever sits in between - nginx, Cloudflare, a tunnel - and
 * hands the list its error state, and its retry button, in seconds. Fifteen
 * leaves room for a slow phone connection on a cold cache.
 */
export const REQUEST_TIMEOUT_MS = 15_000

/** Uploads carry an image of up to a few MB, so they get far longer. */
export const UPLOAD_TIMEOUT_MS = 120_000

const api = axios.create({
  baseURL: API_ROOT,
  timeout: REQUEST_TIMEOUT_MS,

  // No cookies unless a request asks for them. Only /auth/* needs one - the
  // HttpOnly refresh cookie - and those calls opt in. Everything else is either
  // public or carries a bearer token. It matters once the API is on another
  // host: the public reads are cached at Cloudflare's edge with
  // `Access-Control-Allow-Origin: *`, which browsers reject for a credentialed
  // request. Same-origin requests still send cookies either way.
  withCredentials: false,
})

/**
 * The API's own words for a refusal - already in the page's language, see
 * Accept-Language below: its plain-text message, or the first error of a
 * validation problem along with the field it is about. Null when it sent
 * neither: a timeout, no network, an empty body.
 */
export function apiError(err: unknown): { message: string; field: string | null } | null {
  const data = (err as { response?: { data?: unknown } } | null)?.response?.data

  if (typeof data === 'string') return data.length > 0 ? { message: data, field: null } : null

  const errors = (data as { errors?: unknown } | null | undefined)?.errors
  if (errors && typeof errors === 'object') {
    // A field's own error before the one about the whole body. A value that
    // does not parse yields both: "$.deliveryFee" - which field - and "dto", the
    // action's parameter, now missing, which says nothing a shopkeeper can use.
    const entries = Object.entries(errors).sort(
      ([a], [b]) => Number(isParameterName(a)) - Number(isParameterName(b)),
    )

    for (const [field, messages] of entries) {
      if (Array.isArray(messages) && typeof messages[0] === 'string') {
        return { message: messages[0], field }
      }
    }
  }

  return null
}

/**
 * An action's parameter ("dto", "request") rather than a field: fields come as
 * the property's name (StoreName, OpeningHours[1][0].Open) or a JSON path
 * ($.deliveryFee).
 */
function isParameterName(key: string): boolean {
  return /^[a-z]\w*$/.test(key)
}

/** Requests that must never trigger a refresh attempt, to avoid a loop. */
const NO_RETRY_PATHS = ['/auth/login', '/auth/refresh', '/auth/logout']

interface RetryableConfig extends InternalAxiosRequestConfig {
  _retried?: boolean
}

// ===============================
// REQUEST: the language, and the access token
// ===============================
api.interceptors.request.use(async (config) => {
  // The API words its messages - a refused upload, an invalid setting - in
  // the language the page is in. Accept-Language is a header browsers let a
  // cross-origin request carry without a preflight.
  config.headers['Accept-Language'] = i18n.global.locale.value

  // Imported lazily: the store imports this module, and resolving it at module
  // load time would be a circular import.
  const { useAuthStore } = await import('@/stores/auth')
  const auth = useAuthStore()

  if (auth.accessToken) {
    config.headers.Authorization = `Bearer ${auth.accessToken}`
  }

  return config
})

// ===============================
// RESPONSE: refresh once on 401
// ===============================
let refreshInFlight: Promise<boolean> | null = null

api.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const config = error.config as RetryableConfig | undefined

    const isAuthPath = NO_RETRY_PATHS.some((path) => config?.url?.startsWith(path))

    if (error.response?.status !== 401 || !config || config._retried || isAuthPath) {
      return Promise.reject(error)
    }

    config._retried = true

    const { useAuthStore } = await import('@/stores/auth')
    const auth = useAuthStore()

    // Concurrent 401s share a single refresh rather than each spending the
    // refresh token — rotation would invalidate all but the first.
    refreshInFlight ??= auth.refresh().finally(() => {
      refreshInFlight = null
    })

    const refreshed = await refreshInFlight

    if (!refreshed) {
      return Promise.reject(error)
    }

    return api.request(config)
  },
)

export default api
