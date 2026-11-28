/**
 * Where the API lives.
 *
 * Empty by default, which is how the shipped image works: nginx serves the SPA and
 * proxies /api, /images and /promotionsHub, so every request stays same-origin and
 * the bundle never needs to know the API's host.
 *
 * The Portfolio demo is hosted differently — the SPA as static files on Cloudflare,
 * the API on its own subdomain — and sets VITE_API_BASE_URL at build time.
 */
export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')

/**
 * Resolves a path the API serves, such as an uploaded image's `/images/...` URL.
 * Same-origin deployments get the path back unchanged.
 */
export function apiUrl(path: string): string {
  if (!API_BASE_URL || !path.startsWith('/')) return path

  return `${API_BASE_URL}${path}`
}
