import type { Page } from '@playwright/test'
import { test, expect } from './fixtures'

/**
 * Storefront flows.
 *
 * Replaces the Vite scaffold test, which asserted an `<h1>You did it!</h1>` that
 * no view has ever rendered — it would have failed the moment anyone ran it.
 *
 * The API is stubbed at the network layer so these tests exercise the SPA
 * without needing a backend, a database or seeded promotions. Server behaviour
 * is covered by the integration tests instead.
 */

const PROMOTIONS_ROUTE = '**/api/v1/item-promotions/active?*'
const SETTINGS_ROUTE = '**/api/v1/store-settings'
const CATEGORIES_ROUTE = '**/api/v1/item-promotions/categories/all'

function promotion(id: number, name: string, price: number, priceBefore: number) {
  return {
    id,
    name,
    price,
    priceBefore,
    // A 1x1 transparent GIF, so no real image files are needed.
    imageUrl: 'data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7',
    dateStart: '2026-01-01T00:00:00Z',
    dateEnd: '2099-12-31T00:00:00Z',
    status: 'Active',
    archivedAt: null,
    imageMissing: false,
    sourcePromotionId: null,
    categoryId: 1,
    productType: 'default',
    createdByUserId: 1,
    createdByUserName: 'admin',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: null,
  }
}

/**
 * The shop's configuration, which every page now requests before its first paint.
 *
 * Stubbed rather than left to fail so these tests describe a specific shop: the
 * currency and locale asserted below are this object's, not a default.
 */
function settings(overrides: Record<string, unknown> = {}) {
  return {
    storeName: 'Farmácia Teste',
    tagline: null,
    logoUrl: null,
    heroImageUrl: null,
    primaryColor: '#0d6efd',
    secondaryColor: '#198754',
    address: 'Rua Exemplo, 100',
    city: 'Santa Terezinha de Itaipu',
    countryCode: 'BR',
    timeZone: 'America/Sao_Paulo',
    mapQuery: null,
    phone: '(45) 3541-0000',
    whatsAppNumber: '5545999975299',
    whatsAppNumberIsManagedByEnvironment: false,
    email: 'contato@exemplo.com',
    instagramUrl: null,
    facebookUrl: null,
    currency: 'BRL',
    locale: 'pt-BR',
    deliveryEnabled: true,
    pickupEnabled: true,
    deliveryFee: 8,
    minDeliveryTotal: 30,
    deliveryCities: ['Santa Terezinha de Itaipu'],
    collectTaxId: true,
    collectPostalCode: true,
    openingHours: { '1': [{ open: '08:00', close: '18:00' }] },
    footerText: null,
    ...overrides,
  }
}

async function stubApi(page: Page, settingsOverrides: Record<string, unknown> = {}) {
  await page.route(SETTINGS_ROUTE, (route) => route.fulfill({ json: settings(settingsOverrides) }))

  // Every page view reports itself. Unstubbed, each batch went through the dev
  // server's proxy to a backend that was not there - one logged error per test,
  // in a suite that still passed. On the context, not the page: the batch left
  // on navigation goes by sendBeacon from a page already unloading, and a
  // page-level route no longer sees it.
  await page
    .context()
    .route('**/api/v1/analytics/events', (route) =>
      route.fulfill({ status: 202, json: { accepted: 1 } }),
    )

  // The contact page asks a public holiday API and embeds a Google map; a test
  // must not need the internet, nor wait on a third party.
  await page.route('https://date.nager.at/**', (route) => route.fulfill({ json: [] }))
  await page.route('https://www.google.com/maps**', (route) =>
    route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>map</title>' }),
  )

  await page.route(CATEGORIES_ROUTE, (route) =>
    route.fulfill({ json: [{ id: 1, name: 'Genérico' }] }),
  )

  await page.route(PROMOTIONS_ROUTE, async (route) => {
    await route.fulfill({
      json: {
        items: [
          promotion(1, 'Dipirona 500mg', 9.9, 14.5),
          promotion(2, 'Protetor Solar FPS 50', 39.9, 59.9),
        ],
        page: 1,
        pageSize: 12,
        totalItems: 2,
        hasMore: false,
      },
    })
  })
}

/** A signed-in admin, and the reads behind the three admin screens. */
async function stubAdmin(page: Page) {
  await page.route('**/api/v1/auth/refresh', (route) =>
    route.fulfill({
      json: {
        accessToken: 'e2e-access-token',
        expiresAtUtc: '2099-01-01T00:00:00Z',
        username: 'admin',
        role: 'Admin',
      },
    }),
  )

  const live = [
    promotion(1, 'Dipirona 500mg', 9.9, 14.5),
    promotion(2, 'Protetor Solar FPS 50 com um nome comprido de verdade', 39.9, 59.9),
  ]
  const archived = { ...promotion(3, 'Vitamina C', 19.9, 29.9), status: 'Archived' }

  await page.route('**/api/v1/item-promotions/all', (route) => route.fulfill({ json: live }))
  // The admin reads its categories from its own, uncached endpoint.
  await page.route('**/api/v1/categories', (route) =>
    route.fulfill({ json: [{ id: 1, name: 'Genérico' }] }),
  )
  await page.route('**/api/v1/item-promotions?*', (route) =>
    route.fulfill({
      json: { items: [archived], page: 1, pageSize: 24, totalItems: 1, hasMore: false },
    }),
  )
  await page.route('**/api/v1/item-promotions/missing-images/count', (route) =>
    route.fulfill({ json: { count: 0 } }),
  )

  await page.route('**/api/v1/analytics/funnel?*', (route) =>
    route.fulfill({
      json: {
        promotionViews: 120,
        addToCart: 30,
        checkoutStarted: 12,
        whatsAppClicks: 10,
        orders: 9,
        viewToCartRate: 0.25,
        cartToCheckoutRate: 0.4,
        checkoutToHandoffRate: 0.833,
      },
    }),
  )
  await page.route('**/api/v1/analytics/promotions?*', (route) =>
    route.fulfill({
      json: [
        {
          promotionId: 2,
          name: 'Protetor Solar FPS 50 com um nome comprido de verdade',
          status: 'Active',
          sourcePromotionId: 1,
          views: 50,
          addToCart: 10,
          orderedQuantity: 6,
          revenue: 239.4,
          conversionRate: 0.2,
        },
      ],
    }),
  )
  await page.route('**/api/v1/analytics/sales?*', (route) =>
    route.fulfill({
      json: { orders: 9, revenue: 180, averageOrderValue: 20, pickupOrders: 6, deliveryOrders: 3 },
    }),
  )
  await page.route('**/api/v1/analytics/alerts', (route) =>
    route.fulfill({
      json: [{ kind: 'expiring', promotionId: 2, message: '"Protetor Solar" termina em 30/11.' }],
    }),
  )
  await page.route('**/api/v1/exports', (route) =>
    // Every dataset the API offers (backend/Services/ExportService.cs).
    route.fulfill({
      json: [
        'promotions',
        'promotion-performance',
        'funnel-daily',
        'orders',
        'order-items',
        'audit-log',
      ],
    }),
  )
}

/**
 * The width HeroBanner.vue gives the shop's logo on a screen this size: 90% of
 * a phone's width; from 768px up to 800px, and only as tall as the screen
 * leaves past 36rem (576px), never under 6rem (96px). Never wider than the
 * band's own room either way.
 */
function logoWidthFor(screen: { width: number; height: number }, room: number, ratio: number) {
  if (screen.width < 768) return Math.min(screen.width * 0.9, room)

  return Math.min(800, room, Math.max(96, screen.height - 576) * ratio)
}

/**
 * Fails when the page scrolls sideways: the commonest way a layout breaks on a
 * phone, and invisible on the desktop it was built on. The message names the
 * first elements reaching past the edge, which is where to look.
 */
async function expectToFitTheScreen(page: Page) {
  const layout = await page.evaluate(() => {
    const width = document.documentElement.clientWidth
    const describe = (element: Element) =>
      element.tagName.toLowerCase() +
      (element.id ? `#${element.id}` : '') +
      (typeof element.className === 'string' && element.className.trim()
        ? `.${element.className.trim().split(/\s+/).join('.')}`
        : '')

    const past = [...document.querySelectorAll('body *')]
      .filter((element) => element.getBoundingClientRect().right > width + 1)
      .slice(0, 5)
      .map(describe)

    return { scrollWidth: document.documentElement.scrollWidth, width, past }
  })

  expect(
    layout.scrollWidth,
    `the page is wider than the screen; past the edge: ${layout.past.join(', ')}`,
  ).toBeLessThanOrEqual(layout.width)
}

/** Matches a formatted amount regardless of the space Intl puts after the symbol. */
function money(amount: string) {
  return new RegExp(`R\\$\\s?${amount.replace('.', '\\.')}`)
}

test.describe('storefront', () => {
  test('lists the active promotions with both prices', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    await expect(page.getByText('Dipirona 500mg')).toBeVisible()

    // Formatted by Intl from the shop's locale and currency, so a comma decimal
    // separator here is the assertion that pt-BR/BRL reached the formatter.
    await expect(page.getByText(money('9,90'))).toBeVisible()
    await expect(page.getByText(money('14,50'))).toBeVisible()
  })

  test('shows the shop name from its settings', async ({ page }) => {
    await stubApi(page, { storeName: 'Padaria da Esquina' })
    await page.goto('/')

    // Nothing about the shop is in the bundle: the navbar renders what the API said.
    await expect(page.getByRole('navigation').getByText('Padaria da Esquina')).toBeVisible()
  })

  test('filters the grid by search term', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    await page.getByText('Dipirona 500mg').waitFor()

    let requestedSearch: string | null = null

    await page.route(PROMOTIONS_ROUTE, async (route) => {
      requestedSearch = new URL(route.request().url()).searchParams.get('filter.search')

      await route.fulfill({
        json: {
          items: [promotion(1, 'Dipirona 500mg', 9.9, 14.5)],
          page: 1,
          pageSize: 12,
          totalItems: 1,
          hasMore: false,
        },
      })
    })

    await page.getByLabel('Buscar').fill('dipirona')

    // Debounced, so the assertion waits for the request the typing triggers.
    await expect(async () => expect(requestedSearch).toBe('dipirona')).toPass()
    await expect(page.getByText('Protetor Solar FPS 50')).toBeHidden()
  })

  test('adds an item to the cart and reflects it in the total', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    await page.getByText('Dipirona 500mg').waitFor()
    await page
      .getByRole('button', { name: /adicionar/i })
      .first()
      .click()

    await page.goto('/cart')

    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
    await expect(page.getByText(money('9,90')).first()).toBeVisible()
  })

  test('applies the shop delivery fee and minimum, not a hardcoded one', async ({ page }) => {
    // A different shop's numbers: the cart used to carry 8 and 30 as literals.
    await stubApi(page, { deliveryFee: 12.5, minDeliveryTotal: 50 })
    await page.goto('/')

    await page.getByText('Protetor Solar FPS 50').waitFor()
    await page
      .getByRole('button', { name: /adicionar/i })
      .nth(1)
      .click()

    await page.goto('/cart')
    await page.getByLabel('Tipo de entrega').selectOption('delivery')

    // R$39.90 is below this shop's R$50 minimum, so no fee is charged.
    await expect(page.getByText(money('50,00'))).toBeVisible()
    await expect(page.getByText(money('12,50'))).toBeHidden()
  })

  test('keeps the cart across a reload', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    await page.getByText('Dipirona 500mg').waitFor()
    await page
      .getByRole('button', { name: /adicionar/i })
      .first()
      .click()

    await page.reload()
    await page.goto('/cart')

    // Persisted in localStorage with a 24h expiry.
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
  })

  test('publishes structured data for the grid', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    await page.getByText('Dipirona 500mg').waitFor()

    const jsonLd = await page.locator('script[type="application/ld+json"]').first().textContent()
    const parsed = JSON.parse(jsonLd ?? '{}')

    expect(parsed['@type']).toBe('ItemList')
    expect(parsed.itemListElement).toHaveLength(2)
    expect(parsed.itemListElement[0].item.offers.priceCurrency).toBe('BRL')
  })

  test('reports the promotions a visitor actually saw', async ({ page }) => {
    // The grid asked to watch its cards before they existed, so a shop with one
    // page of offers recorded no promotion views at all - the insights funnel
    // started at zero, and nothing anywhere said so.
    await stubApi(page)

    const views: number[] = []
    await page.context().route('**/api/v1/analytics/events', async (route) => {
      const { events } = JSON.parse(route.request().postData() ?? '{"events":[]}') as {
        events: { eventType: string; promotionId?: number }[]
      }
      views.push(
        ...events.filter((e) => e.eventType === 'promotion_view').map((e) => e.promotionId!),
      )
      await route.fulfill({ status: 202, json: { accepted: events.length } })
    })

    await page.goto('/')
    await page.getByText('Dipirona 500mg').waitFor()

    // Batched: sent after five quiet seconds.
    await expect.poll(() => views, { timeout: 10_000 }).toContain(1)
  })

  test('says who the shop is and states its privacy position, from the footer', async ({
    page,
  }) => {
    await stubApi(page)
    await page.goto('/')
    await page.getByText('Dipirona 500mg').waitFor()

    await page.getByRole('contentinfo').getByRole('link', { name: 'Sobre e Privacidade' }).click()

    await expect(page).toHaveURL(/\/about$/)
    await expect(page.getByRole('heading', { name: 'Sobre e Privacidade' })).toBeVisible()
    // The shop's own details, from its settings.
    await expect(page.getByRole('heading', { name: 'Sobre a loja' })).toBeVisible()
    await expect(page.locator('#about').getByText('Farmácia Teste')).toBeVisible()
    await expect(page.locator('#about').getByText('Rua Exemplo, 100')).toBeVisible()
    // The promise is the product's, and a backend test holds the schema to it.
    await expect(page.getByRole('heading', { name: 'Privacidade', exact: true })).toBeVisible()
    await expect(page.getByText(/somente neste dispositivo/i)).toBeVisible()
  })

  test("still answers the privacy page's old address", async ({ page }) => {
    await stubApi(page)
    await page.goto('/privacy')

    await expect(page.getByRole('heading', { name: 'Sobre e Privacidade' })).toBeVisible()
  })
})

test.describe('navigation and floating buttons', () => {
  type Box = { x: number; y: number; width: number; height: number }

  /** On a phone the links sit in the collapsed menu; on a desktop they are in the bar. */
  async function openMenuOnAPhone(page: Page, isMobile: boolean) {
    if (isMobile) await page.getByRole('button', { name: 'Menu' }).click()
  }

  /** Space between two consecutive links: below each other on a phone, beside on a desktop. */
  function gapBetween(a: Box, b: Box, isMobile: boolean) {
    return isMobile ? b.y - (a.y + a.height) : b.x - (a.x + a.width)
  }

  /**
   * The Login button shares the first row with the shop's name. A name too
   * long for the row once pushed the button and the menu toggler onto a row of
   * their own instead of being cut short - on screen, and still wrong.
   */
  async function expectBesideTheShopName(page: Page) {
    const name = (await page.locator('.navbar-brand').boundingBox())!
    const login = (await page.locator('.navbar-end a.nav-account').boundingBox())!

    expect(login.y, 'Login starts above the bottom of the shop name').toBeLessThan(
      name.y + name.height,
    )
    expect(name.y, 'the shop name starts above the bottom of Login').toBeLessThan(
      login.y + login.height,
    )
  }

  /** Whether an element's box lies entirely inside the visible window. */
  async function onScreen(page: Page, selector: string) {
    const box = await page.locator(selector).boundingBox()
    const view = page.viewportSize()!
    return (
      box !== null &&
      box.x >= 0 &&
      box.y >= 0 &&
      box.x + box.width <= view.width &&
      box.y + box.height <= view.height
    )
  }

  test('Login stays at the right of the bar, with no menu to open', async ({ page }) => {
    await stubApi(page)
    await page.goto('/')

    const login = page.locator('.navbar-end a.nav-account')
    await expect(login).toBeVisible()
    expect(await onScreen(page, '.navbar-end a.nav-account')).toBe(true)

    // At the right edge: nothing of the bar's content to its right but the toggler.
    const box = (await login.boundingBox())!
    expect(box.x + box.width).toBeGreaterThan(page.viewportSize()!.width * 0.6)
    await expectBesideTheShopName(page)

    await login.click()
    await expect(page).toHaveURL(/\/login$/)
  })

  test('the cart and WhatsApp float in the corner however far the page scrolls', async ({
    page,
  }) => {
    await stubApi(page)
    await page.goto('/')
    await page.getByText('Dipirona 500mg').waitFor()

    await page
      .getByRole('button', { name: /adicionar/i })
      .first()
      .click()
    // Instant: Bootstrap makes scrolling smooth, and a measurement taken mid-way
    // found the footer still below the fold.
    await page.evaluate(() =>
      window.scrollTo({ top: document.body.scrollHeight, behavior: 'instant' }),
    )

    for (const button of ['.floating-actions a.cart-float', '.floating-actions a.whatsapp-float']) {
      await expect(page.locator(button)).toBeVisible()
      expect(await onScreen(page, button), `${button} on screen`).toBe(true)
    }
    await expect(page.locator('.cart-float .floating-count')).toHaveText('1')

    // At the very bottom the footer's links still take a tap, not the buttons.
    // Measured inside the page, in the same coordinates elementFromPoint uses.
    const footer = await page.evaluate(() => {
      const link = [...document.querySelectorAll('footer a')].find(
        (a) => a.textContent?.trim() === 'Sobre e Privacidade',
      )!
      const r = link.getBoundingClientRect()
      const hit = document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2)

      return {
        taken: hit?.closest('a') === link,
        linkAt: [Math.round(r.x), Math.round(r.y)],
        under: hit ? `${hit.tagName}.${hit.className}` : null,
        scrollY: window.scrollY,
        viewport: window.innerHeight,
        pageHeight: document.documentElement.scrollHeight,
      }
    })
    expect(footer.taken, JSON.stringify(footer)).toBe(true)

    await page.locator('.cart-float').click()
    await expect(page).toHaveURL(/\/cart$/)

    // On the cart itself the button would only lead back here, over the totals;
    // WhatsApp stays.
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
    await expect(page.locator('.cart-float')).toHaveCount(0)
    await expect(page.locator('.floating-actions a.whatsapp-float')).toBeVisible()
  })

  test('the menu links are separate boxes, each big enough to tap', async ({ page, isMobile }) => {
    await stubApi(page)
    await page.goto('/')
    await openMenuOnAPhone(page, isMobile)

    const boxes = await Promise.all(
      (await page.locator('#navbarSupportedContent .nav-link').all()).map((link) =>
        link.boundingBox(),
      ),
    )
    expect(boxes).toHaveLength(3)

    for (const box of boxes) expect(box!.height).toBeGreaterThanOrEqual(44)

    // A gap between every pair, across on a desktop and down on a phone.
    for (let i = 1; i < boxes.length; i++) {
      expect(gapBetween(boxes[i - 1]!, boxes[i]!, isMobile)).toBeGreaterThanOrEqual(4)
    }
  })

  test('a long shop name gives way to the Login button', async ({ page }) => {
    await stubApi(page, {
      storeName: 'Farmácia e Drogaria Popular do Centro de Santa Terezinha de Itaipu',
    })
    await page.goto('/')
    await page.getByText('Dipirona 500mg').waitFor()

    expect(await onScreen(page, '.navbar-end a.nav-account')).toBe(true)
    await expectBesideTheShopName(page)
    await expectToFitTheScreen(page)
  })

  test('the floating buttons stay off the admin screens', async ({ page }) => {
    await stubApi(page)
    await stubAdmin(page)

    await page.goto('/admin')
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()

    await expect(page.locator('.floating-actions')).toHaveCount(0)
  })
})

/**
 * WCAG contrast of an element's text against what is actually behind it:
 * translucent text and backgrounds are composited down to the first opaque
 * layer. Computed in the page, where the colours are.
 */
async function contrastOf(page: Page, selector: string) {
  return page
    .locator(selector)
    .first()
    .evaluate((element) => {
      type Rgba = [number, number, number, number]

      // rgb()/rgba(), and color(srgb ...) for colours made with color-mix().
      const parse = (value: string): Rgba => {
        const numbers = (value.match(/[\d.]+/g) ?? []).map(Number)
        if (value.startsWith('color(')) {
          const [r = 0, g = 0, b = 0, a = 1] = numbers
          return [r * 255, g * 255, b * 255, a]
        }
        const [r = 0, g = 0, b = 0, a = 1] = numbers
        return [r, g, b, a]
      }
      const over = (top: Rgba, under: Rgba): Rgba => [
        top[0] * top[3] + under[0] * (1 - top[3]),
        top[1] * top[3] + under[1] * (1 - top[3]),
        top[2] * top[3] + under[2] * (1 - top[3]),
        1,
      ]
      const luminance = ([r, g, b]: Rgba) => {
        const linear = (c: number) => {
          const s = c / 255
          return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4
        }
        return 0.2126 * linear(r) + 0.7152 * linear(g) + 0.0722 * linear(b)
      }

      const layers: Rgba[] = []
      for (let node: Element | null = element; node; node = node.parentElement) {
        const layer = parse(getComputedStyle(node).backgroundColor)
        if (layer[3] > 0) layers.push(layer)
        if (layer[3] >= 1) break
      }
      let background: Rgba = [255, 255, 255, 1]
      for (const layer of layers.reverse()) background = over(layer, background)

      const text = over(parse(getComputedStyle(element).color), background)
      const [light, dark] = [luminance(text), luminance(background)].sort((a, b) => b - a)

      return {
        ratio: Math.round(((light! + 0.05) / (dark! + 0.05)) * 100) / 100,
        text: getComputedStyle(element).color,
        background: `rgb(${background.slice(0, 3).map(Math.round).join(', ')})`,
      }
    })
}

test.describe('day and night', () => {
  const FOUR_HUNDRED_DAYS = 400 * 24 * 60 * 60

  function theme(page: Page) {
    return page.evaluate(() => document.documentElement.getAttribute('data-bs-theme'))
  }

  function bodyBackground(page: Page) {
    return page.evaluate(() => getComputedStyle(document.body).backgroundColor)
  }

  async function themeCookie(page: Page) {
    return (await page.context().cookies()).find((cookie) => cookie.name === 'storefront_theme')
  }

  /** The next few days as a floating date, so the card counts down. */
  function inDays(days: number) {
    return new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10) + 'T00:00:00'
  }

  test('a first visit is day, even on a system set to dark, and sets no cookie', async ({
    page,
  }) => {
    await page.emulateMedia({ colorScheme: 'dark' })
    await stubApi(page)
    await page.goto('/')
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()

    expect(await theme(page)).toBe('light')
    expect(await bodyBackground(page)).toBe('rgb(255, 255, 255)')
    await expect(page.getByRole('button', { name: 'Modo noturno' })).toHaveAttribute(
      'aria-pressed',
      'false',
    )
    expect(await themeCookie(page)).toBeUndefined()

    // Login in the default blue, by day: 4.27:1 when it sat on the bar's grey.
    const login = await contrastOf(page, '.navbar-end .nav-account')
    expect(login.ratio, JSON.stringify(login)).toBeGreaterThanOrEqual(4.5)
  })

  test('the button switches to night, and the choice outlives a reload for 400 days', async ({
    page,
  }) => {
    await stubApi(page)
    await page.goto('/')
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()

    const toggle = page.getByRole('button', { name: 'Modo noturno' })
    await toggle.click()

    await expect(toggle).toHaveAttribute('aria-pressed', 'true')
    expect(await theme(page)).toBe('dark')
    expect(await bodyBackground(page)).toBe('rgb(33, 37, 41)')

    const saved = (await themeCookie(page))!
    expect(saved.value).toBe('dark')
    expect(saved.path).toBe('/')
    // SameSite is pinned by the unit test on the cookie string: the WebKit that
    // Playwright runs on Windows reports every cookie as SameSite=None.
    // Not a session cookie (expires -1): 400 days from now, give or take the test.
    expect(Math.abs(saved.expires - (Date.now() / 1000 + FOUR_HUNDRED_DAYS))).toBeLessThan(120)

    await page.reload()
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
    expect(await theme(page)).toBe('dark')
    await expect(toggle).toHaveAttribute('aria-pressed', 'true')

    // Back to day is a choice too, and is kept as one.
    await toggle.click()
    expect(await theme(page)).toBe('light')
    expect((await themeCookie(page))!.value).toBe('light')
  })

  test('a saved night is on the page before the app has run', async ({ page, baseURL }) => {
    // Left to the app, the page would be drawn in day colours first and flash
    // white on every visit. Held here: the app's own script, so whatever is on
    // <html> meanwhile came from index.html.
    await page.context().addCookies([{ name: 'storefront_theme', value: 'dark', url: baseURL! }])
    await stubApi(page)

    let release!: () => void
    const held = new Promise<void>((resolve) => (release = resolve))
    await page.route(/\/(src\/main\.ts|assets\/index-[^/]+\.js)(\?.*)?$/, async (route) => {
      await held
      await route.continue()
    })

    // Not 'domcontentloaded': that waits for the module script being held.
    // Once the body's #app is parsed, everything in <head> has run.
    await page.goto('/', { waitUntil: 'commit' })
    await page.locator('#app').waitFor({ state: 'attached' })

    expect(await theme(page)).toBe('dark')
    expect(await page.locator('#app').innerHTML()).toBe('')

    release()
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
  })

  test('every colour the shop chose for a white card stays readable at night', async ({
    page,
    baseURL,
  }) => {
    await page.context().addCookies([{ name: 'storefront_theme', value: 'dark', url: baseURL! }])
    await stubApi(page)
    // A card with all of it at once: discount, last days, prescription.
    await page.route(PROMOTIONS_ROUTE, (route) =>
      route.fulfill({
        json: {
          items: [
            {
              ...promotion(1, 'Dipirona 500mg', 9.9, 14.5),
              dateEnd: inDays(2),
              requiresPrescription: true,
            },
            promotion(2, 'Protetor Solar FPS 50', 39.9, 59.9),
          ],
          page: 1,
          pageSize: 12,
          totalItems: 2,
          hasMore: false,
        },
      }),
    )

    await page.goto('/')
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
    expect(await theme(page)).toBe('dark')

    const texts = [
      '.promo-name',
      '.promo-saved',
      '.promo-ending__validity',
      '.promo-rx',
      '.results-count__urgent',
      '.card small.text-muted',
      '.card-footer .btn-outline-dark',
      '.navbar-end .nav-account',
      '.navbar-end .nav-theme',
      'footer a',
    ]

    // Bootstrap's text colours as the other pages use them: errors in the cart
    // and the checkout, rates in the insights. Sampled here rather than by
    // driving each page into the state that shows one.
    const utilities = ['text-danger', 'text-success', 'text-primary', 'text-warning', 'text-muted']
    await page.evaluate((classes) => {
      for (const name of classes) {
        const sample = document.createElement('small')
        sample.className = `d-block ${name}`
        sample.dataset.sample = name
        sample.textContent = name
        document.querySelector('main, #app')!.appendChild(sample)
      }
    }, utilities)

    for (const selector of [...texts, ...utilities.map((name) => `[data-sample="${name}"]`)]) {
      // Present, or a missing element would pass by measuring nothing.
      await expect(page.locator(selector).first(), `${selector} on the page`).toBeVisible()
      const measured = await contrastOf(page, selector)
      expect(measured.ratio, `${selector}: ${JSON.stringify(measured)}`).toBeGreaterThanOrEqual(4.5)
    }
  })
})

test.describe("the shop's colours", () => {
  /**
   * One of each kind of element the shop's colours reach, added to the page:
   * the pages that use them each need a different state to show them.
   */
  async function addSamples(page: Page) {
    await page.evaluate(() => {
      document.querySelector('#app')!.insertAdjacentHTML(
        'beforeend',
        `<div class="container py-3">
           <a href="#sample" data-sample="link">link</a>
           <span class="text-primary" data-sample="text-primary">text-primary</span>
           <button type="button" class="btn btn-outline-primary" data-sample="outline">outline</button>
           <button type="button" class="btn btn-primary" data-sample="primary">primary</button>
           <button type="button" class="btn btn-success" data-sample="success">success</button>
         </div>`,
      )
    })
  }

  /**
   * The shop's colours land after the first paint, and Bootstrap animates
   * colour changes for 0.15 s: measured too soon, a button is half-way from
   * Bootstrap blue to the shop's colour.
   */
  async function settled(page: Page) {
    await page.waitForFunction(() =>
      document.getAnimations().every((animation) => !(animation instanceof CSSTransition)),
    )
  }

  // A colour white reads on, and one it does not: the second is the one that
  // used to be unreadable as text, and on which white text cannot be read.
  const SHOPS = [
    { name: 'deep purple', primary: [111, 66, 193], secondary: [15, 118, 110] },
    { name: 'highlighter yellow', primary: [255, 214, 10], secondary: [168, 230, 207] },
  ] as const
  const hex = (rgb: readonly number[]) =>
    '#' + rgb.map((c) => c.toString(16).padStart(2, '0')).join('')
  const css = (rgb: readonly number[]) => `rgb(${rgb.join(', ')})`

  for (const shop of SHOPS) {
    for (const mode of ['light', 'dark']) {
      test(`${shop.name} fills the buttons and the bar, and every text in or on it reads (${mode})`, async ({
        page,
        baseURL,
      }) => {
        await page.context().addCookies([{ name: 'storefront_theme', value: mode, url: baseURL! }])
        await stubApi(page, {
          primaryColor: hex(shop.primary),
          secondaryColor: hex(shop.secondary),
        })
        await page.goto('/')
        await expect(page.getByText('Dipirona 500mg')).toBeVisible()
        await addSamples(page)

        // The colour itself, as picked, wherever it is a fill.
        const fills = [
          ['[data-sample="primary"]', shop.primary],
          ['[data-sample="success"]', shop.secondary],
          ['.nav-boxes .nav-link.active', shop.primary],
          ['.chip--on', shop.primary],
        ] as const
        for (const [selector, rgb] of fills) {
          await expect(page.locator(selector).first()).toHaveCSS('background-color', css(rgb))
        }
        await settled(page)

        // And nothing written in it, or on it, is lost.
        for (const selector of [
          '[data-sample="link"]',
          '[data-sample="text-primary"]',
          '[data-sample="outline"]',
          '[data-sample="primary"]',
          '[data-sample="success"]',
          '.nav-boxes .nav-link.active',
          '.chip--on',
          // On the bar's own surface, not the page's.
          '.navbar-end .nav-account',
        ]) {
          const measured = await contrastOf(page, selector)
          expect(measured.ratio, `${selector}: ${JSON.stringify(measured)}`).toBeGreaterThanOrEqual(
            4.5,
          )
        }
      })
    }
  }

  test('a colour that reads as it is reaches links and outlines unchanged', async ({ page }) => {
    // The rules for links, .text-primary and the outline buttons used to lose
    // to Bootstrap's own, which load after them: every shop got Bootstrap blue.
    await stubApi(page, { primaryColor: '#6f42c1' })
    await page.goto('/')
    await expect(page.getByText('Dipirona 500mg')).toBeVisible()
    await addSamples(page)

    for (const selector of [
      '[data-sample="link"]',
      '[data-sample="text-primary"]',
      '[data-sample="outline"]',
      '.navbar-end .nav-account',
    ]) {
      await expect(page.locator(selector).first(), selector).toHaveCSS('color', 'rgb(111, 66, 193)')
    }
  })
})

test.describe('buying', () => {
  /**
   * Where an order ends: WhatsApp, in a new tab. The fixture refuses any request
   * that leaves the machine, so wa.me answers from here; the order's message is
   * in the address it was opened at.
   */
  async function catchWhatsApp(page: Page) {
    await page
      .context()
      .route('https://wa.me/**', (route) =>
        route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>WhatsApp</title>' }),
      )
  }

  /** What the shop records of each order, answered as the API does. */
  async function recordOrders(page: Page) {
    const orders: unknown[] = []
    await page.route('**/api/v1/orders', async (route) => {
      orders.push(route.request().postDataJSON())
      await route.fulfill({ status: 201, json: { orderNumber: 'R7K2Q9', total: 0 } })
    })
    return orders
  }

  /** From the grid to the cart, the way a visitor goes: the card's button, then the cart's. */
  async function addToCartAndOpenIt(page: Page, name: string) {
    await page.goto('/')
    await page
      .locator('.card', { hasText: name })
      .getByRole('button', { name: /adicionar/i })
      .click()
    await page.locator('.cart-float').click()

    await expect(page).toHaveURL(/\/cart$/)
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }

  /** Confirms the order, and returns who WhatsApp was opened to and with what. */
  async function confirm(page: Page) {
    await page.getByRole('button', { name: 'Confirmar Pedido' }).click()

    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()

    const opened = page.waitForEvent('popup')
    await dialog.getByRole('button', { name: 'Confirmar', exact: true }).click()
    const whatsApp = await opened
    await whatsApp.waitForURL(/wa\.me/)

    const url = new URL(whatsApp.url())
    await whatsApp.close()

    return { to: url.pathname.slice(1), message: url.searchParams.get('text') ?? '' }
  }

  /** The order is through: back on the storefront, the cart emptied for the next one. */
  async function expectDone(page: Page) {
    await expect(page).toHaveURL(/127\.0\.0\.1:\d+\/$/)
    await expect(page.locator('.cart-float')).toBeVisible()
    await expect(page.locator('.cart-float .floating-count')).toHaveCount(0)
  }

  test('picks an item up in store: grid, cart, checkout, WhatsApp, and the order recorded', async ({
    page,
  }) => {
    // A shop that does not ask for a tax id: no document number is typed here.
    await stubApi(page, { collectTaxId: false })
    const orders = await recordOrders(page)
    await catchWhatsApp(page)

    await addToCartAndOpenIt(page, 'Dipirona 500mg')
    await page.getByLabel('Tipo de entrega').selectOption('pickup')
    await page.getByRole('link', { name: 'Continuar' }).click()

    await expect(page).toHaveURL(/\/checkout$/)
    // Nothing to deliver, so no address to ask for.
    await expect(page.getByLabel('Rua')).toHaveCount(0)
    await page.getByLabel('Nome completo').fill('Cliente de Teste')
    await page.locator('#payment-method').selectOption('pix')

    const { to, message } = await confirm(page)

    expect(to).toBe('5545999975299')
    // WhatsApp's own bold: *...*. The number is the one the API recorded it under.
    expect(message).toContain('*Farmácia Teste* #R7K2Q9')
    expect(message).toContain('Nome completo: Cliente de Teste')
    expect(message).toContain('Retirada no local')
    expect(message).not.toContain('Endereço de Entrega')
    expect(message).toContain('Dipirona 500mg x1')
    expect(message).toContain('Forma de Pagamento: Pix')
    expect(message).toMatch(/Total: R\$\s?9,90/)

    expect(orders).toEqual([
      {
        fulfillmentType: 'pickup',
        paymentMethod: 'pix',
        deliveryCity: null,
        deliveryFee: 0,
        items: [{ promotionId: 1, name: 'Dipirona 500mg', unitPrice: 9.9, quantity: 1 }],
      },
    ])
    await expectDone(page)
  })

  test('has an item delivered: address, fee and change in the message, only the city recorded', async ({
    page,
  }) => {
    await stubApi(page, { collectTaxId: false })
    const orders = await recordOrders(page)
    await catchWhatsApp(page)

    await addToCartAndOpenIt(page, 'Protetor Solar FPS 50')
    await page.getByLabel('Tipo de entrega').selectOption('delivery')
    // Over the shop's R$ 30 minimum, so its R$ 8 fee applies: 39,90 + 8,00.
    await expect(page.getByText(money('47,90'))).toBeVisible()
    await page.getByRole('link', { name: 'Continuar' }).click()

    await expect(page).toHaveURL(/\/checkout$/)
    await page.getByLabel('Nome completo').fill('Cliente de Teste')
    await page.locator('#payment-method').selectOption('onDelivery')
    await page.locator('#delivery-payment').selectOption('cash')
    await page.getByLabel('Troco para quanto?').fill('50')
    await page.getByLabel('Rua').fill('Rua das Acácias')
    await page.getByLabel('Número').fill('120')
    await page.getByLabel('Bairro').fill('Centro')
    await page.getByLabel('CEP').fill('85875-000')
    await page.getByLabel('Complemento').fill('Casa 2')
    // The shop delivers to one city, so it is filled in rather than asked.
    await expect(page.getByText('Cidade: Santa Terezinha de Itaipu')).toBeVisible()

    const { to, message } = await confirm(page)

    expect(to).toBe('5545999975299')
    // WhatsApp's own bold: *...*. The number is the one the API recorded it under.
    expect(message).toContain('*Farmácia Teste* #R7K2Q9')
    expect(message).toContain('Endereço de Entrega')
    for (const line of [
      'Rua: Rua das Acácias',
      'Número: 120',
      'Complemento: Casa 2',
      'Bairro: Centro',
      'Cidade: Santa Terezinha de Itaipu',
      'CEP: 85875-000',
    ]) {
      expect(message).toContain(line)
    }
    expect(message).toContain('Protetor Solar FPS 50 x1')
    expect(message).toMatch(/Na entrega \(Dinheiro\) - Troco para quanto\? R\$\s?50,00/)
    expect(message).toMatch(/Total: R\$\s?47,90/)

    expect(orders).toEqual([
      {
        fulfillmentType: 'delivery',
        paymentMethod: 'cash',
        deliveryCity: 'Santa Terezinha de Itaipu',
        deliveryFee: 8,
        items: [{ promotionId: 2, name: 'Protetor Solar FPS 50', unitPrice: 39.9, quantity: 1 }],
      },
    ])
    // The customer stays in the message: the API gets the city and nothing else.
    expect(JSON.stringify(orders)).not.toMatch(/Cliente de Teste|Acácias|85875|Casa 2/)
    await expectDone(page)
  })
})

test.describe('layout', () => {
  // Run in every project, desktop and phone: nothing should scroll sideways
  // on any of them, and on a phone it is the first thing that breaks.

  test('/cart with items in it fits the screen', async ({ page }) => {
    // The empty cart always fit. With items, each row - photo, name, quantity,
    // total, "Remover" - pushed 62 to 84 px past a phone's edge.
    await stubApi(page)
    await page.goto('/')

    await page.getByText('Protetor Solar FPS 50').waitFor()
    const add = page.getByRole('button', { name: /adicionar/i })
    await add.nth(0).click()
    await add.nth(1).click()

    await page.goto('/cart')
    await page.getByText('Protetor Solar FPS 50').waitFor()

    await expectToFitTheScreen(page)
  })

  test('the phone menu closes once a page is chosen', async ({ page, isMobile }) => {
    // Bootstrap's collapse closed only on its own button; in a single-page app
    // the page changed underneath and the menu stayed open over it.
    test.skip(!isMobile, 'The menu only collapses at phone width.')

    await stubApi(page)
    await page.goto('/')

    const menu = page.locator('#navbarSupportedContent')
    await page.getByRole('button', { name: 'Menu' }).click()
    await expect(menu).toBeVisible()

    await menu.getByRole('link', { name: /carrinho/i }).click()

    await expect(page).toHaveURL(/\/cart$/)
    await expect(menu).toBeHidden()
  })

  test("the hero shows the shop's picture, and its name where there is room", async ({
    page,
    isMobile,
  }) => {
    // The hero was once cut down to text because the brand above it had pushed
    // the first offer to 571px of a phone's 844. The brand came back on the
    // condition that it does not do that again - tried with the longest name
    // the suite has, which wraps over lines of its own.
    const name = 'Farmácia e Drogaria Popular do Centro de Santa Terezinha de Itaipu'
    await stubApi(page, { storeName: name })
    await page.goto('/')
    await page.getByText('Dipirona 500mg').waitFor()

    // On a phone the bar above names the shop; a line of its own here cost
    // half of the first offer (below). The text is there either way.
    const brand = page.locator('.hero-brand')
    await expect(brand).toBeVisible({ visible: !isMobile })
    await expect(brand).toHaveText(name)

    // Drawn, not a broken-image box the same size.
    const picture = page.locator('.hero-image')
    await expect(picture).toBeVisible()
    await expect
      .poll(() => picture.evaluate((img: HTMLImageElement) => img.naturalWidth))
      .toBeGreaterThan(0)

    // At least half of the first offer on the first screen: what a visitor
    // sees without scrolling, and the half ProductGrid waits for before it
    // counts the offer as seen. The name's line on an iPhone 14 left 47%.
    const card = (await page.locator('.card').first().boundingBox())!
    const screen = page.viewportSize()!.height
    const shown = (screen - card.y) / card.height
    expect(
      shown,
      `${Math.round(shown * 100)}% of the first offer on screen`,
    ).toBeGreaterThanOrEqual(0.5)

    await expectToFitTheScreen(page)
  })

  test('the hero shows the picture the settings name, and the placeholder if it will not load', async ({
    page,
  }) => {
    const picture = page.locator('.hero-image')
    const drawn = () => picture.evaluate((img: HTMLImageElement) => img.naturalWidth)

    // A file from the frontend's public folder, as the admin's hint suggests.
    await stubApi(page, { heroImageUrl: '/og-image.jpg' })
    await page.goto('/')
    await expect(picture).toHaveAttribute('src', '/og-image.jpg')
    await expect.poll(drawn).toBeGreaterThan(0)

    // Moved, renamed, mistyped: a torn-image icon at the top of the shop is
    // worse than the placeholder. Refused outright rather than left to the
    // server, whose SPA fallback would answer with the home page instead.
    await page.route('**/sumiu.jpg', (route) => route.fulfill({ status: 404 }))
    await page.route(SETTINGS_ROUTE, (route) =>
      route.fulfill({ json: settings({ heroImageUrl: '/sumiu.jpg' }) }),
    )
    await page.reload()
    await expect(picture).toHaveAttribute('src', /^data:image\/svg\+xml/)
    await expect.poll(drawn).toBeGreaterThan(0)
  })

  test("the shop's logo heads the offers' band, 90% of the screen up to 800px", async ({
    page,
  }) => {
    // Every other layout test runs with no logo, so nothing else here would
    // notice it pushing the first offer below the fold, or the page wider
    // than the screen.
    await stubApi(page, { logoUrl: '/logoFarma.jpg' })
    await page.goto('/')

    const logo = page.locator('.hero img.hero-logo')
    await expect
      .poll(() => logo.evaluate((img: HTMLImageElement) => img.naturalWidth))
      .toBeGreaterThan(0)

    const box = (await logo.boundingBox())!
    const screen = page.viewportSize()!
    const room = await page.locator('.hero .hero-layout').evaluate((el) => el.clientWidth)
    const ratio = await logo.evaluate(
      (img: HTMLImageElement) => img.naturalWidth / img.naturalHeight,
    )
    expect(box.width).toBeCloseTo(logoWidthFor(screen, room, ratio), 0)

    // Inside the offers' band, above "Promoções da semana".
    const band = (await page.locator('.hero').boundingBox())!
    expect(box.y, 'the logo inside the band').toBeGreaterThanOrEqual(band.y)
    expect(box.y + box.height, 'the logo inside the band').toBeLessThanOrEqual(band.y + band.height)
    const title = (await page.getByRole('heading', { level: 1 }).boundingBox())!
    expect(title.y, 'the offers title under the logo').toBeGreaterThanOrEqual(
      box.y + box.height - 1,
    )

    // One image of the brand: not in the bar too, and no picture beside it.
    await expect(page.locator('nav img')).toHaveCount(0)
    await expect(page.locator('.hero-image')).toHaveCount(0)

    // The logo costs height, and half of the first offer on the first screen
    // is still the line (see the first-screen test above) - on a phone, where
    // that is tight, as anywhere else.
    await expect(page.getByText('Protetor Solar FPS 50')).toBeVisible()
    const card = (await page.locator('.card').first().boundingBox())!
    const shown = (screen.height - card.y) / card.height
    expect(
      shown,
      `${Math.round(shown * 100)}% of the first offer on screen`,
    ).toBeGreaterThanOrEqual(0.5)

    await expectToFitTheScreen(page)
  })

  // What each page shows once its data is in: measured before that, a page
  // fits trivially. Waited for by content rather than by network silence,
  // which is the flaky way.
  const ready: Record<string, (page: Page) => Promise<void>> = {
    '/': (page) => expect(page.getByText('Protetor Solar FPS 50')).toBeVisible(),
    '/cart': (page) => expect(page.getByRole('heading', { name: 'Meu Carrinho' })).toBeVisible(),
    '/checkout': (page) =>
      expect(page.getByRole('heading', { name: 'Pagamento', exact: true })).toBeVisible(),
    '/contact': (page) => expect(page.getByText('Rua Exemplo, 100').first()).toBeVisible(),
    '/about': (page) =>
      expect(page.getByRole('heading', { name: 'Sobre e Privacidade' })).toBeVisible(),
    '/login': (page) => expect(page.getByLabel('Usuário')).toBeVisible(),
    '/admin': (page) =>
      expect(page.getByText('Protetor Solar FPS 50 com um nome comprido de verdade')).toBeVisible(),
    '/admin/insights': (page) =>
      expect(
        page.getByText('Protetor Solar FPS 50 com um nome comprido de verdade').first(),
      ).toBeVisible(),
    '/admin/settings': (page) => expect(page.locator('#store-name')).toHaveValue('Farmácia Teste'),
  }

  for (const path of ['/', '/cart', '/checkout', '/contact', '/about', '/login']) {
    test(`${path} fits the screen`, async ({ page }) => {
      await stubApi(page)
      await page.route('**/api/v1/auth/refresh', (route) => route.fulfill({ status: 401 }))

      await page.goto(path)
      await ready[path]!(page)

      await expectToFitTheScreen(page)
    })
  }

  for (const path of ['/admin', '/admin/insights', '/admin/settings']) {
    test(`${path} fits the screen for a signed-in admin`, async ({ page }) => {
      await stubApi(page)
      await stubAdmin(page)

      await page.goto(path)
      await ready[path]!(page)

      await expectToFitTheScreen(page)
    })
  }
})

test.describe('admin area', () => {
  test('redirects an anonymous visitor to the login page', async ({ page }) => {
    await stubApi(page)

    // The refresh call fails for an anonymous visitor, so the guard bounces them.
    await page.route('**/api/v1/auth/refresh', (route) =>
      route.fulfill({ status: 401, json: { title: 'Sessão expirada.' } }),
    )

    await page.goto('/admin')

    await expect(page).toHaveURL(/\/login/)
    await expect(page.getByLabel('Usuário')).toBeVisible()
  })

  test('shows a single message for wrong credentials', async ({ page }) => {
    await stubApi(page)
    await page.route('**/api/v1/auth/refresh', (route) => route.fulfill({ status: 401 }))
    await page.route('**/api/v1/auth/login', (route) =>
      route.fulfill({ status: 401, body: 'Usuário ou senha incorretos.' }),
    )

    await page.goto('/login')

    await page.getByLabel('Usuário').fill('admin')
    await page.getByLabel('Senha').fill('wrong')
    await page.getByRole('button', { name: /entrar/i }).click()

    await expect(page.getByText('Usuário ou senha incorretos.')).toBeVisible()
    // Still on the login page: no client-side credential check can be bypassed.
    await expect(page).toHaveURL(/\/login/)
  })

  test('uploads the hero picture, and saves its address with the rest of the form', async ({
    page,
  }) => {
    await stubApi(page)
    await stubAdmin(page)

    // The answer names a file the dev server really has, so the preview can
    // be seen to draw it.
    let uploaded: string | null = null
    await page.route('**/api/v1/item-promotions/media-assets', (route) => {
      uploaded = route.request().postDataBuffer()?.toString('latin1') ?? null
      return route.fulfill({
        json: {
          id: 9,
          url: '/og-image.jpg',
          mimeType: 'image/jpeg',
          byteSize: 1234,
          isMissing: false,
          createdAt: '2026-11-28T00:00:00Z',
        },
      })
    })

    let saved: Record<string, unknown> | null = null
    await page.route(SETTINGS_ROUTE, (route) => {
      if (route.request().method() !== 'PUT') return route.fallback()

      saved = route.request().postDataJSON()
      return route.fulfill({ json: settings(saved!) })
    })

    await page.goto('/admin/settings')
    await expect(page.locator('#store-name')).toHaveValue('Farmácia Teste')

    // A PNG's signature is enough: the stubbed API judges nothing.
    await page.locator('#hero-image-file').setInputFiles({
      name: 'topo.png',
      mimeType: 'image/png',
      buffer: Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    })

    await expect(page.getByText('Imagem enviada. Salve para usá-la no topo.')).toBeVisible()
    expect(uploaded).toContain('filename="topo.png"')
    await expect(page.locator('#hero-image-url')).toHaveValue('/og-image.jpg')

    const preview = page.getByRole('img', { name: 'Prévia da imagem do topo' })
    await expect
      .poll(() => preview.evaluate((img: HTMLImageElement) => img.naturalWidth))
      .toBeGreaterThan(0)

    // Uploaded is not saved: the storefront changes when the form does.
    expect(saved).toBeNull()

    await page.getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByText('Configurações salvas')).toBeVisible()
    expect(saved).toMatchObject({ heroImageUrl: '/og-image.jpg' })
  })

  test('does not ship any credential in the bundle', async ({ page }) => {
    // The admin password used to be the literal string "1234" in the JS.
    const scripts: string[] = []

    page.on('response', async (response) => {
      if (response.url().endsWith('.js')) {
        scripts.push(await response.text().catch(() => ''))
      }
    })

    await stubApi(page)
    await page.route('**/api/v1/auth/refresh', (route) => route.fulfill({ status: 401 }))
    await page.goto('/login')
    await page.getByLabel('Usuário').waitFor()

    const bundle = scripts.join('\n')

    expect(bundle).not.toContain('ADMIN_PASSWORD')
    expect(bundle).not.toContain('admin_authenticated')
  })
})
