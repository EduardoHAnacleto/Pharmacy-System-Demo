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

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue(), vueJsx(), vueDevTools(), demoHostingHeaders()],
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
