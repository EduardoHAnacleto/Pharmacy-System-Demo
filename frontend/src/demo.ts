/**
 * Portfolio demo switches. All off unless VITE_DEMO_MODE=true at build time, so
 * the shipped image behaves exactly as before.
 *
 * The demo is a public sandbox embedded in a developer portfolio: visitors share
 * one admin account, and placing an order must not message anyone on WhatsApp.
 */
export const DEMO_MODE = import.meta.env.VITE_DEMO_MODE === 'true'

/**
 * The shared demo admin. Not a secret: the demo resets every few hours and these
 * are printed on the sign-in screen on purpose. Must match Demo:AdminUsername and
 * Demo:AdminPassword in the API's appsettings.Portfolio.json.
 */
export const DEMO_CREDENTIALS = {
  username: import.meta.env.VITE_DEMO_USERNAME || 'demo',
  password: import.meta.env.VITE_DEMO_PASSWORD || 'portfolio-demo',
}
