import process from 'node:process'
import { defineConfig, devices } from '@playwright/test'

/**
 * https://playwright.dev/docs/test-configuration
 */

/**
 * Escape hatch for environments that ship a preinstalled Chromium.
 *
 * Playwright resolves its browser by an exact build number, so a container with a
 * slightly older Chromium than this @playwright/test expects fails to launch even
 * though a perfectly usable binary is present. Setting
 * `PLAYWRIGHT_CHROMIUM_PATH=/path/to/chrome` points it at that binary instead.
 *
 * CI never sets it and downloads its own browsers, so CI behaviour is unchanged.
 */
const chromiumPath = process.env.PLAYWRIGHT_CHROMIUM_PATH

/** e2e/stub-backend.mjs: where the app's /api proxy points during these tests. */
const stubBackendPort = 5199

/**
 * The app under test, on 127.0.0.1 and nothing else.
 *
 * "localhost" was ambiguous: on Windows Vite bound only [::1], and Firefox now
 * and then resolved localhost to 127.0.0.1 and was refused - a test failing at
 * page.goto with NS_ERROR_CONNECTION_REFUSED, a different one each run. Both
 * the server and the browser are told the same address instead.
 */
const appPort = process.env.CI ? 4173 : 5173
const appUrl = `http://127.0.0.1:${appPort}`

export default defineConfig({
  testDir: './e2e',

  timeout: 30 * 1000,
  expect: {
    timeout: 5000,
  },

  /* Fail the build on CI if a test.only was left in the source. */
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  workers: process.env.CI ? 1 : undefined,
  reporter: process.env.CI ? [['line'], ['html', { open: 'never' }]] : 'html',

  use: {
    actionTimeout: 0,

    /* Dev server locally for a fast loop; the built bundle on CI, which is what ships. */
    baseURL: appUrl,

    trace: 'on-first-retry',

    // No windows, here or on CI: five browsers opening and closing over the
    // desktop for every run is noise. `npx playwright test --headed` (or
    // `--ui`) shows them when watching is the point.
    headless: true,
  },

  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        ...(chromiumPath ? { launchOptions: { executablePath: chromiumPath } } : {}),
      },
    },
    {
      name: 'firefox',
      use: { ...devices['Desktop Firefox'] },
    },
    {
      name: 'webkit',
      use: { ...devices['Desktop Safari'] },
    },

    // Phones: a shopper is most likely on one, and so is a shopkeeper editing
    // an offer from behind the counter. Real device viewports, touch and
    // user agents - the narrow layout is where overflow and hidden controls are.
    {
      name: 'mobile-chrome',
      use: {
        ...devices['Pixel 7'],
        ...(chromiumPath ? { launchOptions: { executablePath: chromiumPath } } : {}),
      },
    },
    {
      name: 'mobile-safari',
      use: { ...devices['iPhone 14'] },
    },
  ],

  webServer: [
    // What the app's /api proxy reaches during these tests: see the file.
    {
      command: 'node e2e/stub-backend.mjs',
      port: stubBackendPort,
      reuseExistingServer: !process.env.CI,
    },
    {
      command: `${process.env.CI ? 'npm run preview' : 'npm run dev'} -- --host 127.0.0.1 --port ${appPort} --strictPort`,
      url: appUrl,
      reuseExistingServer: !process.env.CI,
      // The tests see the app as a customer would: no Vue DevTools overlay.
      env: { VITE_DEV_API_TARGET: `http://127.0.0.1:${stubBackendPort}`, VUE_DEVTOOLS: 'off' },
    },
  ],
})
