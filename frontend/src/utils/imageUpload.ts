/**
 * THE IMAGE SIZE LIMIT, CHECKED BEFORE THE UPLOAD
 *
 * The API refuses an image over Uploads:MaxFileSizeBytes (5 MB unless the shop
 * configures otherwise) with a 413 and a sentence the admin screen shows as it
 * is. Checking the same number here, as the file is chosen, means a phone does
 * not spend its data plan sending a 12 MB photo only to be told no - and the
 * admin learns it before filling in the rest of the form.
 *
 * The server stays the authority: if the shop raises its limit and this is not
 * raised with it, a file between the two is refused here first, and a file the
 * server would refuse still gets the server's message. Change both together.
 */

const BYTES_PER_MEGABYTE = 1024 * 1024

/** The largest image the API accepts by default: 5 MB. */
export const MAX_IMAGE_BYTES = 5 * BYTES_PER_MEGABYTE

/**
 * A size in megabytes with at most one decimal, rounded up.
 *
 * Up, so a file one byte over the limit never reads as the limit itself — the
 * same rounding the API uses in its own message.
 */
export function megabytes(bytes: number, locale?: string): string {
  const rounded = Math.ceil((bytes * 10) / BYTES_PER_MEGABYTE) / 10

  return new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(rounded)
}
