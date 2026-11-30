// The backend the end-to-end dev server proxies /api to.
//
// Tests stub the API in the browser (page.route), but not every request can be
// caught there: the analytics batch the storefront sends by sendBeacon as a
// page unloads leaves after the page's routes are gone. Those went through
// Vite's proxy to localhost:5000, where nothing listens, and every test run
// logged a proxy error per navigation - noise that would have hidden a real
// one. This answers them instead.
//
// Only the beacon is accepted. Anything else that gets this far escaped the
// tests' stubs: it is refused with a 503 and named on stderr, which Playwright
// prints with the run.

import { createServer } from 'node:http'

const port = Number(process.env.STUB_BACKEND_PORT ?? 5199)

createServer((request, response) => {
  if (request.method === 'POST' && request.url?.startsWith('/api/v1/analytics/events')) {
    request.resume()
    response.writeHead(202, { 'content-type': 'application/json' })
    response.end('{"accepted":0}')
    return
  }

  console.error(`[stub-backend] no test stubbed ${request.method} ${request.url}`)
  response.writeHead(503, { 'content-type': 'text/plain' })
  response.end('Not stubbed by any end-to-end test.')
}).listen(port, '127.0.0.1', () => console.log(`[stub-backend] listening on ${port}`))
