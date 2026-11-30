import { test as base, expect } from '@playwright/test'

/**
 * EVERY TEST FAILS ON A SILENT ERROR
 *
 * The suite passed while the dev server logged a proxy error per test: the
 * storefront posts its analytics events, no test stubbed that route, and Vite
 * forwarded each batch to a backend that was not there. Nothing failed, so
 * nothing was noticed - which is exactly how a real error would go unnoticed
 * too.
 *
 * So every test now runs watched, and fails at the end if the page:
 * - threw an uncaught error;
 * - logged a console error, or a Vue or vue-i18n warning;
 * - called an API route the test did not stub (answered 503 here, never
 *   forwarded to whatever happens to listen on the proxy's port);
 * - tried to leave the machine - the contact page asks a public holiday API,
 *   and a test must not depend on the internet or on a third party's uptime.
 *
 * "Failed to load resource" console lines are left out: browsers log one for
 * every 4xx, and several tests answer 401 on purpose. Unexpected calls are
 * caught by the routing above instead.
 */

const WARNINGS_THAT_ARE_ERRORS = /\[Vue warn\]|\[intlify\]/

export const test = base.extend<{ silentErrors: string[] }>({
  silentErrors: [
    async ({ page, baseURL }, use) => {
      const problems: string[] = []
      const origin = new URL(baseURL!).origin

      // Registered before anything a test declares, and Playwright runs the
      // newest matching handler first: every stub a test adds takes precedence,
      // and only what no test stubbed falls through to here. On the context,
      // not the page: a page route outranks every context route, so a catch-all
      // here would swallow the stubs tests put on the context.
      await page.context().route(
        (url) => url.origin !== origin || url.pathname.startsWith('/api/'),
        (route) => {
          const request = route.request()
          const url = new URL(request.url())

          if (url.origin !== origin) {
            problems.push(`request left the test: ${request.method()} ${url.origin}${url.pathname}`)
            return route.abort()
          }

          problems.push(`API call no test stubbed: ${request.method()} ${url.pathname}`)
          return route.fulfill({ status: 503, body: 'Not stubbed by this test.' })
        },
      )

      page.on('pageerror', (error) => problems.push(`uncaught: ${error.message}`))

      page.on('console', (message) => {
        const text = message.text()

        if (message.type() === 'error' && !text.startsWith('Failed to load resource')) {
          problems.push(`console.error: ${text}`)
        } else if (message.type() === 'warning' && WARNINGS_THAT_ARE_ERRORS.test(text)) {
          problems.push(`console.warn: ${text}`)
        }
      })

      await use(problems)

      expect(problems, 'errors nothing else would have reported').toEqual([])
    },
    { auto: true },
  ],
})

export { expect }
