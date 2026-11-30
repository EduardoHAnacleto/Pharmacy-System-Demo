import { fileURLToPath, URL } from 'node:url'

import { defineConfig, type Plugin } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueJsx from '@vitejs/plugin-vue-jsx'
import vueDevTools from 'vite-plugin-vue-devtools'

// The app talks to the API through same-origin relative paths, which nginx
// proxies in the container image (see nginx.conf). The dev server has to
// mirror those three routes so the same code works under `npm run dev`.
const backendTarget = process.env.VITE_DEV_API_TARGET ?? 'http://localhost:5000'

/**
 * Cloudflare static-hosting headers for the Portfolio demo build only
 * (VITE_DEMO_MODE=true); the shipped image is untouched.
 *
 * The demo is embedded in an iframe by the portfolio hub, so it says who may
 * frame it. Generated rather than committed under public/ because the hub's
 * domain is a deploy-time decision: set DEMO_FRAME_ANCESTORS in the build
 * environment, e.g. "'self' https://portfolio.example.com".
 */
function demoHostingHeaders(): Plugin {
  return {
    name: 'demo-hosting-headers',
    apply: 'build',
    generateBundle() {
      if (process.env.VITE_DEMO_MODE !== 'true') return

      const ancestors = process.env.DEMO_FRAME_ANCESTORS || "'self' http://localhost:3010"

      this.emitFile({
        type: 'asset',
        fileName: '_headers',
        source: `/*\n  Content-Security-Policy: frame-ancestors ${ancestors}\n`,
      })
    },
  }
}

/**
 * The demo build's static HTML in English (lang, title, description, link
 * preview): the demo is a New Zealand shop, and the page is otherwise Portuguese
 * until the app mounts and loads the shop's settings. The shipped image keeps
 * index.html as it is.
 */
function demoEnglishHtml(): Plugin {
  const english: Array<[string, string]> = [
    ['<html lang="pt-BR">', '<html lang="en-NZ">'],
    ['<title>Promoções</title>', '<title>Offers</title>'],
    [
      '<meta property="og:title" content="Promoções" />',
      '<meta property="og:title" content="Offers" />',
    ],
    [
      'Confira as promoções da semana e monte seu pedido para retirada ou entrega.',
      "See this week's offers and put together your order for pickup or delivery.",
    ],
  ]

  return {
    name: 'demo-english-html',
    transformIndexHtml(html) {
      if (process.env.VITE_DEMO_MODE !== 'true') return html
      return english.reduce((out, [pt, en]) => out.split(pt).join(en), html)
    },
  }
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue(), vueJsx(), vueDevTools(), demoHostingHeaders(), demoEnglishHtml()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    proxy: {
      '/api': { target: backendTarget, changeOrigin: true },
      '/images': { target: backendTarget, changeOrigin: true },
      '/promotionsHub': { target: backendTarget, changeOrigin: true, ws: true },
    },
  },
})
