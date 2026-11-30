import { fileURLToPath } from 'node:url'
import { mergeConfig, defineConfig, configDefaults } from 'vitest/config'
import viteConfig from './vite.config'

export default mergeConfig(
  viteConfig,
  defineConfig({
    test: {
      environment: 'jsdom',
      // The app reads VITE_ENABLED_LOCALES at load (src/i18n/index.ts); one left
      // set in the shell - by a build command run there before - would change
      // what every test starts in. A test that needs it stubs it.
      env: { VITE_ENABLED_LOCALES: '' },
      exclude: [...configDefaults.exclude, 'e2e/**'],
      root: fileURLToPath(new URL('./', import.meta.url)),

      // `npm run test:coverage`. Every source file is measured, not just the
      // ones some test happens to import: a file no test touches has to show
      // up as 0%, or the number flatters exactly the code nobody checked.
      coverage: {
        provider: 'v8',
        include: ['src/**/*.{ts,vue}'],
        exclude: [
          'src/**/__tests__/**',
          // Bootstrap only: createApp, plugins, mount. Exercised by every E2E
          // run, and by nothing a unit test could assert on.
          'src/main.ts',
        ],
        reporter: ['text-summary', 'json-summary', 'html'],

        // A floor, not a target: the run fails below it, so coverage cannot
        // drift down unnoticed. Measured when set: 99.4% lines, 98.9%
        // statements, 96.0% branches, 99.0% functions.
        thresholds: {
          lines: 95,
          statements: 95,
          branches: 95,
          functions: 95,
        },
      },
    },
  }),
)
