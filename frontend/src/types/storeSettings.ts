import { DEFAULT_LOCALE, enabledLocales } from '@/i18n'

/** One continuous span the shop is open, as `HH:mm` strings. */
export interface OpeningRange {
  open: string
  close: string
}

/** Weekday number (1 = Monday, 7 = Sunday) to its open/close ranges. */
export type OpeningHours = Record<string, OpeningRange[]>

/**
 * Everything about this shop that used to be hardcoded.
 *
 * Mirrors `StoreSettingsDto` on the API. Every field is public — it is the
 * information printed on the page — so it is fetched without authentication
 * before the first render.
 */
export interface StoreSettings {
  storeName: string
  tagline: string | null
  logoUrl: string | null
  /** The picture beside the hero's title; null shows the placeholder. */
  heroImageUrl: string | null
  primaryColor: string
  secondaryColor: string

  address: string | null
  city: string | null
  countryCode: string
  timeZone: string
  mapQuery: string | null

  phone: string | null
  whatsAppNumber: string | null

  /**
   * True when the API is overriding the stored number from `Store:WhatsAppNumber`.
   *
   * Read-only: the admin screen shows the field as managed elsewhere rather than
   * letting an operator edit a value that will not take effect.
   */
  whatsAppNumberIsManagedByEnvironment: boolean

  email: string | null
  instagramUrl: string | null
  facebookUrl: string | null

  currency: string
  locale: string

  /**
   * The languages this deployment offers, the first one its default - set by
   * whoever runs it (ENABLED_LOCALES in the API's .env), not by the shop.
   * Read-only: the admin picks `locale` among these. `locale` is always one of
   * them; the API answers with the default when a stored one was disabled.
   */
  enabledLocales: string[]

  deliveryEnabled: boolean
  pickupEnabled: boolean
  deliveryFee: number
  minDeliveryTotal: number
  deliveryCities: string[]

  collectTaxId: boolean
  collectPostalCode: boolean

  openingHours: OpeningHours

  /**
   * Who is legally behind the shop, and who is answerable for what it dispenses.
   *
   * Named for the concept rather than the market: businessNumber holds a CNPJ in
   * Brazil and an NZBN in New Zealand, and the labels that spell those out live
   * in the translations. All three are optional — a shop that has not filled
   * them in simply renders no compliance block.
   */
  businessNumber: string | null
  technicalManagerName: string | null
  technicalManagerLicense: string | null

  footerText: string | null
}

/**
 * The shape the admin form submits.
 *
 * Identical to the read model because the API takes a full replacement — the
 * settings screen edits every field on one form, so there is nothing for a
 * partial update to express.
 */
export type StoreSettingsUpdate = StoreSettings

/**
 * Used until the API responds, and as the fallback when it cannot be reached.
 *
 * A storefront that renders with neutral defaults is worth more than one that
 * shows nothing because a settings request failed, so these values are
 * deliberately generic rather than pharmacy-specific - and in no language: no
 * name rather than "Loja", which an English build showed until the shop's own
 * arrived, and the build's default locale (VITE_ENABLED_LOCALES).
 */
export const DEFAULT_SETTINGS: StoreSettings = {
  storeName: '',
  tagline: null,
  logoUrl: null,
  heroImageUrl: null,
  primaryColor: '#0d6efd',
  secondaryColor: '#198754',

  address: null,
  city: null,
  countryCode: 'BR',
  timeZone: 'America/Sao_Paulo',
  mapQuery: null,

  phone: null,
  whatsAppNumber: null,
  whatsAppNumberIsManagedByEnvironment: false,
  email: null,
  instagramUrl: null,
  facebookUrl: null,

  currency: 'BRL',
  locale: DEFAULT_LOCALE,
  enabledLocales: [...enabledLocales.value],
  deliveryEnabled: true,
  pickupEnabled: true,
  deliveryFee: 0,
  minDeliveryTotal: 0,
  deliveryCities: [],

  collectTaxId: true,
  collectPostalCode: true,

  openingHours: {},

  businessNumber: null,
  technicalManagerName: null,
  technicalManagerLicense: null,

  footerText: null,
}
