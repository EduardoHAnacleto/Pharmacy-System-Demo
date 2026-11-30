import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useCheckoutStore } from '@/stores/checkout'
import { useSettingsStore } from '@/stores/settings'

/** Appends both check digits to nine base digits, the way CPFs are issued. */
function withCheckDigits(base: string): string {
  const digit = (digits: string, weightStart: number) => {
    const sum = [...digits].reduce((acc, d, i) => acc + Number(d) * (weightStart - i), 0)
    const result = (sum * 10) % 11
    return result === 10 ? 0 : result
  }

  const first = digit(base, 10)
  return base + first + digit(base + first, 11)
}

/** The first base whose check digit computes to 10 at the given position. */
function baseWhereDigitWraps(position: 'first' | 'second'): string {
  for (let n = 100_000_000; ; n++) {
    const base = String(n)
    const raw = (digits: string, weightStart: number) =>
      ([...digits].reduce((acc, d, i) => acc + Number(d) * (weightStart - i), 0) * 10) % 11

    if (position === 'first' && raw(base, 10) === 10) return base
    if (position === 'second') {
      const full = withCheckDigits(base)
      if (raw(full.slice(0, 10), 11) === 10) return base
    }
  }
}

describe('checkout form', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    const settings = useSettingsStore()
    settings.settings.collectTaxId = true
    settings.settings.collectPostalCode = true
    settings.settings.deliveryCities = ['Bauru']
  })

  it('accepts a CPF whose check digit wraps from 10 to 0, at either position', () => {
    // The wrap is where hand-written CPF checks usually go wrong.
    const checkout = useCheckoutStore()

    checkout.cpf = withCheckDigits(baseWhereDigitWraps('first'))
    expect(checkout.isCpfValid).toBe(true)

    checkout.cpf = withCheckDigits(baseWhereDigitWraps('second'))
    expect(checkout.isCpfValid).toBe(true)
  })

  it('validates the form for the fulfilment chosen', () => {
    const checkout = useCheckoutStore()

    checkout.buyerName = 'Ana'
    expect(checkout.isFormValid).toBe(true)

    checkout.deliveryType = 'delivery'
    expect(checkout.isFormValid).toBe(false)

    Object.assign(checkout, {
      fullName: 'Ana Souza',
      cpf: withCheckDigits('123456789'),
      cep: '17000-000',
      city: 'bauru',
      neighborhood: 'Centro',
      street: 'Rua 1',
      number: '10',
    })
    expect(checkout.isFormValid).toBe(true)
  })

  it('fills in the only city a shop serves, and nothing when it serves several', () => {
    const checkout = useCheckoutStore()

    checkout.applyDefaultCity()
    expect(checkout.city).toBe('Bauru')

    useSettingsStore().settings.deliveryCities = ['Bauru', 'Agudos']
    checkout.city = ''
    checkout.applyDefaultCity()
    expect(checkout.city).toBe('')
  })

  it('forgets every field on reset, since they never leave the browser anyway', () => {
    const checkout = useCheckoutStore()
    Object.assign(checkout, {
      deliveryType: 'delivery',
      showErrors: true,
      paymentMethod: 'pix',
      deliveryPaymentType: 'cash',
      cashChangeFor: 50,
      buyerName: 'Ana',
      fullName: 'Ana Souza',
      cpf: '1',
      cep: '1',
      neighborhood: 'x',
      street: 'x',
      number: '1',
      complement: 'x',
      city: 'Bauru',
    })

    checkout.reset()

    expect(checkout.$state).toEqual(useCheckoutStore().$state)
    expect(checkout.deliveryType).toBe('pickup')
    expect(checkout.fullName).toBe('')
    expect(checkout.cashChangeFor).toBeNull()
  })
})
