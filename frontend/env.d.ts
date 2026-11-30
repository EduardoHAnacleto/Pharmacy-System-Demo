/// <reference types="vite/client" />

// Two VITE_* variables, and no more. Vite inlines these at build time, which
// would bake shop-specific values into the bundle; everything configurable about
// a shop still comes from /api/v1/store-settings at runtime instead.
//
// The exceptions are facts about the deployment, not the shop, that the page
// needs before the API has answered:
//
// - where that API lives. It cannot come from the API itself: empty for the
//   all-in-one image and `npm run dev` (nginx or Vite's proxy serve /api on the
//   same origin), set for Cloudflare Pages, where the SPA and the API are on
//   different hosts;
// - which languages it offers, so the first paint is already in the default
//   one. The API's ENABLED_LOCALES still has the last word once it answers.
//
// The VITE_DEMO_* variables exist only for the Portfolio demo build (see
// README_DEMO.md). Left unset — as every other build leaves them — the app
// behaves exactly as it always has.
interface ImportMetaEnv {
  /** Origin of the API, e.g. https://api.example.com. No trailing /api/v1. */
  readonly VITE_API_BASE_URL?: string

  /**
   * The languages this build is for, comma-separated, first one the default:
   * the value of ENABLED_LOCALES. Empty: every language with translations.
   */
  readonly VITE_ENABLED_LOCALES?: string

  /** "true" turns on the demo affordances (credentials hint, no WhatsApp handoff). */
  readonly VITE_DEMO_MODE?: string
  readonly VITE_DEMO_USERNAME?: string
  readonly VITE_DEMO_PASSWORD?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
