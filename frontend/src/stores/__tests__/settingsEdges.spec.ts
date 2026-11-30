import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useSettingsStore } from '@/stores/settings'
import * as service from '@/services/storeSettingsService'
import { DEFAULT_SETTINGS } from '@/types/storeSettings'

describe('settings store, the rest', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('reads an unset WhatsApp number as none', () => {
    const settings = useSettingsStore()

    settings.settings.whatsAppNumber = ''
    expect(settings.whatsAppNumber).toBeNull()

    settings.settings.whatsAppNumber = '5514999990000'
    expect(settings.whatsAppNumber).toBe('5514999990000')
  })

  it("lists the day's opening ranges for display, in the shop's time zone", () => {
    const settings = useSettingsStore()
    settings.settings.timeZone = 'America/Sao_Paulo'
    settings.settings.openingHours = { '5': [{ open: '08:00', close: '18:00' }] }

    // Friday in São Paulo.
    expect(settings.scheduleFor(new Date('2026-11-27T15:00:00Z'))).toEqual([
      { open: '08:00', close: '18:00' },
    ])
    expect(settings.scheduleFor(new Date('2026-11-29T15:00:00Z'))).toEqual([])
  })

  it('treats a malformed range as closed rather than guessing', () => {
    const settings = useSettingsStore()
    settings.settings.timeZone = 'America/Sao_Paulo'
    settings.settings.openingHours = { '5': [{ open: '8h', close: '18:00' }] }

    expect(settings.isOpenAt(new Date('2026-11-27T15:00:00Z'))).toBe(false)
  })

  it('ignores a second load while one is still on its way', async () => {
    let release: (value: typeof DEFAULT_SETTINGS) => void = () => {}
    const fetch = vi
      .spyOn(service, 'getStoreSettings')
      .mockReturnValue(new Promise((resolve) => (release = resolve)))

    const settings = useSettingsStore()
    const first = settings.load()
    await settings.load()

    release({ ...DEFAULT_SETTINGS })
    await first

    expect(fetch).toHaveBeenCalledTimes(1)
  })

  it('saves and re-applies the branding at once', async () => {
    vi.spyOn(service, 'updateStoreSettings').mockResolvedValue({
      ...DEFAULT_SETTINGS,
      storeName: 'Nova',
      primaryColor: '#123456',
    })

    const settings = useSettingsStore()
    await settings.save({} as never)

    expect(settings.settings.storeName).toBe('Nova')
    expect(document.documentElement.style.getPropertyValue('--brand-primary')).toBe('#123456')
  })

  it('publishes each colour with the variants that keep it readable, and ignores a non-colour', () => {
    const style = document.documentElement.style
    const settings = useSettingsStore()

    // A highlighter yellow: black on it, and darkened before it is used as text.
    settings.settings.primaryColor = '#ffd60a'
    settings.settings.secondaryColor = '#0f766e'
    settings.applyBranding()

    expect(style.getPropertyValue('--brand-primary-on')).toBe('#000000')
    expect(style.getPropertyValue('--brand-primary-text-day')).toBe('#806b05')
    expect(style.getPropertyValue('--brand-secondary')).toBe('#0f766e')
    expect(style.getPropertyValue('--brand-secondary-on')).toBe('#ffffff')

    // Not something the API would send, but nothing breaks: the last good one stays.
    settings.settings.primaryColor = 'transparent'
    settings.applyBranding()

    expect(style.getPropertyValue('--brand-primary')).toBe('#ffd60a')
  })
})
