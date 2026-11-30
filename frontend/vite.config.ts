import { readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { fileURLToPath, URL } from 'node:url'

import { defineConfig, type Plugin } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueJsx from '@vitejs/plugin-vue-jsx'
import vueDevTools from 'vite-plugin-vue-devtools'
import type { SupportedLocale } from './src/i18n/catalog'
import { buildLocales, localizeIndexHtml, webManifest } from './src/i18n/shell'

/**
 * index.html and the web manifest in the build's default language: the first
 * of VITE_ENABLED_LOCALES, or Portuguese when it is unset. See src/i18n/shell.ts.
 *
 * Read in configResolved, where Vite has the mode's own .env files merged with
 * the process environment - the same values import.meta.env gives the app. A
 * locale with no translations throws there, which fails the build.
 */
function localizedShell(): Plugin {
  let locale: SupportedLocale

  return {
    name: 'storefront:localized-shell',
    configResolved(config) {
      locale = buildLocales(config.env.VITE_ENABLED_LOCALES)[0]!
    },
    transformIndexHtml: (html) => localizeIndexHtml(html, locale),
    // Served by the dev server, emitted into dist by the build.
    configureServer(server) {
      server.middlewares.use('/manifest.webmanifest', (_request, response) => {
        response.setHeader('Content-Type', 'application/manifest+json')
        response.end(webManifest(locale))
      })
    },
    generateBundle() {
      this.emitFile({
        type: 'asset',
        fileName: 'manifest.webmanifest',
        source: webManifest(locale),
      })
    },
  }
}

/**
 * The Portfolio demo build only (VITE_DEMO_MODE=true): lets the portfolio hub
 * frame the shop. Every other build is untouched.
 *
 * public/_headers forbids framing for the real shop (frame-ancestors 'none'
 * and X-Frame-Options: DENY) - right for a shop, but the demo exists to be
 * shown inside the hub. After Vite has copied public/ into the output, this
 * rewrites that one rule to DEMO_FRAME_ANCESTORS and drops X-Frame-Options,
 * which has no way to name an allowed site; HSTS, nosniff, Referrer-Policy
 * and Permissions-Policy stay as they are. If the rule is not found - the file
 * changed upstream - the build fails, rather than shipping a demo the hub
 * cannot show.
 */
function demoFrameAncestors(): Plugin {
  let outDir = 'dist'

  return {
    name: 'storefront:demo-frame-ancestors',
    apply: 'build',
    configResolved(config) {
      outDir = resolve(config.root, config.build.outDir)
    },
    closeBundle() {
      if (process.env.VITE_DEMO_MODE !== 'true') return

      const ancestors = process.env.DEMO_FRAME_ANCESTORS || "'self' http://localhost:3010"
      const file = resolve(outDir, '_headers')
      const original = readFileSync(file, 'utf8')

      const framing = /^(\s*)Content-Security-Policy: frame-ancestors 'none'\s*$/m
      const denyLine = /^\s*X-Frame-Options: DENY[ \t]*\r?\n/m
      if (!framing.test(original) || !denyLine.test(original)) {
        throw new Error(
          `${file}: expected "frame-ancestors 'none'" and "X-Frame-Options: DENY" to replace for the demo`,
        )
      }

      writeFileSync(
        file,
        original
          .replace(framing, `$1Content-Security-Policy: frame-ancestors ${ancestors}`)
          .replace(denyLine, ''),
      )
    },
  }
}

// Unless VITE_API_BASE_URL is set (Cloudflare Pages builds), the app talks to the
// API through same-origin relative paths, which nginx proxies in the container
// image (see nginx.conf). The dev server mirrors those routes so the same code
// works under `npm run dev`.
const backendTarget = process.env.VITE_DEV_API_TARGET ?? 'http://localhost:5000'

// Off when the end-to-end tests start the dev server (playwright.config.ts sets
// it): the DevTools button floats over the bottom of every page, and a test
// asking "can the visitor tap the footer's Privacy link?" found the DevTools
// button there instead - an overlay no customer ever sees.
const devTools = process.env.VUE_DEVTOOLS === 'off' ? [] : [vueDevTools()]

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue(), vueJsx(), localizedShell(), demoFrameAncestors(), ...devTools],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    proxy: {
      '/api': { target: backendTarget, changeOrigin: true },
      '/images': { target: backendTarget, changeOrigin: true },
    },
  },
})
