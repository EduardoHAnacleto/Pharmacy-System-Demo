/**
 * Waits before each automatic retry of a load the page cannot do without.
 *
 * Three tries over about twenty seconds: enough to ride out a deploy or a
 * restart of the API container, few enough that a real outage does not turn
 * every open tab into a steady drip of requests against a host that is down.
 * After the last one, recovery is the visitor's "try again" button.
 */
export const RETRY_DELAYS_MS = [2_000, 5_000, 15_000] as const

/** The wait before retry number `attempt` (0-based), or null once they are spent. */
export function retryDelay(attempt: number): number | null {
  return RETRY_DELAYS_MS[attempt] ?? null
}
