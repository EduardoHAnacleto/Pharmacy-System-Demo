export interface Holiday {
  date: string
  localName: string
  name: string

  /**
   * False for a holiday kept in some regions only, which `counties` then lists
   * (ISO 3166-2 codes, such as NZ-WGN or BR-SP); true for a national one.
   */
  global?: boolean
  counties?: string[] | null
}

/**
 * Whether a holiday is kept throughout the country.
 *
 * A regional one says nothing about a given shop: Nager.Date lists every
 * region's day for the country (in New Zealand, eleven provincial anniversary
 * days a year), and the shop's settings do not say which region it is in. An
 * absent flag counts as national, as every holiday did before the flag was read.
 */
export function isNationwide(holiday: Holiday): boolean {
  return holiday.global !== false
}

/**
 * Public holidays for a country, from the Nager.Date open API.
 *
 * The country is a parameter rather than the `/BR` that used to be written into
 * the URL: a shop in New Zealand needs New Zealand's holidays, and its opening
 * hours are wrong on Waitangi Day otherwise.
 */
export async function getHolidays(year: number, countryCode: string): Promise<Holiday[]> {
  const country = countryCode.trim().toUpperCase()

  if (!/^[A-Z]{2}$/.test(country)) {
    throw new Error(`Código de país inválido: ${countryCode}`)
  }

  const response = await fetch(`https://date.nager.at/api/v3/PublicHolidays/${year}/${country}`)

  if (!response.ok) {
    throw new Error('Erro ao buscar feriados')
  }

  return response.json()
}
