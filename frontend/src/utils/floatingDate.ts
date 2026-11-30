/**
 * PROMOTION DATES ARE FLOATING
 *
 * The API keeps a promotion's window as wall-clock times with no zone — "1
 * December, midnight" — and the storefront reads them against the visitor's
 * own clock: see promotionUrgency.ts here, and VisibleAt in the API's
 * PromotionService. Nothing about them is UTC, so nothing here may route them
 * through UTC.
 *
 * The admin's edit form did exactly that. It parsed "2026-12-01T00:00:00" as
 * local midnight and took the calendar date of the UTC instant with
 * toISOString(): in any zone ahead of UTC that is the day before. Saving the
 * form stored that day, so every edit made in New Zealand moved the promotion
 * back by one. And sending toISOString() back had the API echo the dates with
 * a "Z" that a later read does not carry, so in Brazil the list showed the day
 * before right after a save, until the next reload.
 *
 * Both directions are plain string work, with no Date in between, which is
 * what makes them independent of the zone the browser happens to be in.
 */

const DATE_PART = /^(\d{4}-\d{2}-\d{2})(?:$|T)/

/** The calendar date of an API date-time, for an `<input type="date">`; '' when unreadable. */
export function toDateInput(value: string | null | undefined): string {
  const match = value ? DATE_PART.exec(value) : null

  return match ? match[1]! : ''
}

/** A date from an `<input type="date">`, as the API's floating midnight of that day. */
export function fromDateInput(date: string): string {
  return `${date}T00:00:00`
}
