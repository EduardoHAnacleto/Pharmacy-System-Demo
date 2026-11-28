/// <reference types="vite/client" />

// Shop-specific values are deliberately not VITE_* variables: Vite inlines them at
// build time, which would bake one shop into the image. Everything a shop
// configures comes from /api/v1/store-settings at runtime instead.
//
// The variables below exist only for the Portfolio demo build (see
// README_DEMO.md). Left unset — as the shipped image leaves them — the app
// behaves exactly as it always has.
interface ImportMetaEnv {
  /** Absolute API origin when the API is not same-origin, e.g. https://api.example.com */
  readonly VITE_API_BASE_URL?: string
  /** "true" turns on the demo affordances (credentials hint, no WhatsApp handoff). */
  readonly VITE_DEMO_MODE?: string
  readonly VITE_DEMO_USERNAME?: string
  readonly VITE_DEMO_PASSWORD?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
