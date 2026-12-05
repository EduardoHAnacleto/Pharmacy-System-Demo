import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter, type Router } from 'vue-router'
import i18n, { DEFAULT_LOCALE, setLocale } from '@/i18n'
import { useAuthStore } from '@/stores/auth'
import { usePromotionsStore } from '@/stores/promotions'
import { useSettingsStore } from '@/stores/settings'
import type { ItemPromotion } from '@/types/itemPromotion'

const categoriesApi = {
  getAdminCategories: vi.fn(),
  createCategory: vi.fn(),
  renameCategory: vi.fn(),
  deleteCategory: vi.fn(),
}

vi.mock('@/services/itemPromotionService', () => ({
  getAdminCategories: (...a: unknown[]) => categoriesApi.getAdminCategories(...a),
  createCategory: (...a: unknown[]) => categoriesApi.createCategory(...a),
  renameCategory: (...a: unknown[]) => categoriesApi.renameCategory(...a),
  deleteCategory: (...a: unknown[]) => categoriesApi.deleteCategory(...a),
}))

const { default: AdminView } = await import('@/views/AdminView.vue')

const Blank = defineComponent({ render: () => h('div') })
const copy = (key: string, values?: Record<string, unknown>) => i18n.global.t(key, values ?? {})

function endingIn(days: number): string {
  const end = new Date()
  end.setDate(end.getDate() + days)
  end.setHours(23, 0, 0, 0)
  return end.toISOString()
}

function promotion(id: number, extra: Partial<ItemPromotion> = {}): ItemPromotion {
  return {
    id,
    name: `Promo ${id}`,
    price: 9.9,
    priceBefore: 19.9,
    imageUrl: `/images/promotions/${id}.png`,
    dateStart: '2026-01-01T00:00:00Z',
    dateEnd: endingIn(60),
    requiresPrescription: false,
    status: 'Active',
    archivedAt: null,
    imageMissing: false,
    sourcePromotionId: null,
    categoryId: 1,
    productType: 'default',
    createdByUserId: 1,
    createdByUserName: 'admin',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: null,
    ...extra,
  }
}

let wrapper: VueWrapper
let router: Router

async function mountAdmin(
  setup: (store: ReturnType<typeof usePromotionsStore>) => void = () => {},
) {
  const store = usePromotionsStore()
  vi.spyOn(store, 'loadPromotions').mockResolvedValue()
  vi.spyOn(store, 'loadArchived').mockResolvedValue()
  vi.spyOn(store, 'loadMissingImageCount').mockResolvedValue()
  setup(store)

  router = createRouter({
    history: createMemoryHistory(),
    routes: ['/admin', '/admin/insights', '/admin/settings', '/login'].map((path) => ({
      path,
      component: Blank,
    })),
  })
  await router.push('/admin')
  await router.isReady()

  wrapper = mount(AdminView, { global: { plugins: [i18n, router] } })
  await flushPromises()

  return store
}

const button = (text: string) => wrapper.findAll('button').find((b) => b.text() === text)!

async function fillForm(values: {
  name?: string
  price?: string
  priceBefore?: string
  start?: string
  end?: string
  category?: string
}) {
  if (values.name !== undefined) await wrapper.find('#promotion-name').setValue(values.name)
  if (values.price !== undefined) await wrapper.find('#promotion-price').setValue(values.price)
  if (values.priceBefore !== undefined)
    await wrapper.find('#promotion-price-before').setValue(values.priceBefore)
  if (values.start !== undefined) await wrapper.find('#promotion-start').setValue(values.start)
  if (values.end !== undefined) await wrapper.find('#promotion-end').setValue(values.end)
  if (values.category !== undefined)
    await wrapper.find('#promotion-category').setValue(values.category)
}

async function chooseImage() {
  const input = wrapper.find('#promotion-image')
  Object.defineProperty(input.element, 'files', {
    value: [new File(['png'], 'p.png', { type: 'image/png' })],
    configurable: true,
  })
  await input.trigger('change')

  // The preview comes from a FileReader, which finishes when it finishes: a
  // fixed wait passed alone and failed under the load of the full suite. While
  // editing, an <img> is already there with the current image, so what is
  // awaited is the new file's data URL, not the element.
  await vi.waitFor(() => {
    const src = wrapper.find('img.img-thumbnail').attributes('src')
    if (!src?.startsWith('data:')) throw new Error('preview not rendered yet')
  })
}

describe('AdminView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    Object.values(categoriesApi).forEach((fn) => fn.mockReset())
    categoriesApi.getAdminCategories.mockResolvedValue([
      { id: 1, name: 'Generico' },
      { id: 2, name: 'Higiene' },
    ])
    vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
  })

  afterEach(() => {
    wrapper?.unmount()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  // ===============================
  // LISTS
  // ===============================

  it('loads the promotions, the archive and the missing-image count, and marks each row', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [
        promotion(1, { imageMissing: true }),
        promotion(2, { sourcePromotionId: 1, status: 'Draft' }),
      ]
      s.archived = [
        promotion(3, { status: 'Archived' }),
        promotion(4, { status: 'Archived', imageMissing: true }),
      ]
      s.missingImageCount = 1
    })

    expect(store.loadPromotions).toHaveBeenCalled()
    expect(store.loadArchived).toHaveBeenCalled()
    expect(store.loadMissingImageCount).toHaveBeenCalled()

    const text = wrapper.text()
    expect(text).toContain(copy('admin.missingImages', { count: 1 }))
    expect(text).toContain(copy('admin.reactivatedFrom', { id: 1 }))
    expect(text).toContain(copy('admin.statusLabel.Draft'))
    expect(wrapper.findAll('img.img-thumbnail')).toHaveLength(1)
  })

  it("names each status in the shop's language", async () => {
    // The labels used to be a Portuguese table outside i18n, so the English
    // admin read "Ativa", "Rascunho" and "Arquivada" in its Status column.
    setLocale('en-NZ')
    try {
      await mountAdmin((s) => {
        s.promotions = [
          promotion(1),
          promotion(2, { status: 'Draft' }),
          promotion(3, { status: 'Scheduled' }),
          promotion(4, { status: 'Expired' }),
        ]
      })

      const badges = wrapper.findAll('td .badge').map((b) => b.text())
      expect(badges).toEqual(expect.arrayContaining(['Active', 'Draft', 'Scheduled', 'Expired']))
      expect(wrapper.text()).not.toMatch(/Ativa|Rascunho|Agendada|Expirada/)
    } finally {
      setLocale(DEFAULT_LOCALE)
    }
  })

  it('says so when there is nothing to list', async () => {
    categoriesApi.getAdminCategories.mockRejectedValue(new Error('offline'))
    await mountAdmin()

    const text = wrapper.text()
    expect(text).toContain(copy('admin.noPromotions'))
    expect(text).toContain(copy('admin.noArchived'))
    expect(text).toContain(copy('admin.noCategories'))
  })

  // ===============================
  // CREATE / EDIT
  // ===============================

  it('refuses an incomplete form, or a "discount" that is not one', async () => {
    const store = await mountAdmin()
    const add = vi.spyOn(store, 'addPromotion')

    await button(copy('admin.savePromotion')).trigger('click')
    expect(wrapper.text()).toContain(copy('admin.formInvalid'))

    await fillForm({
      name: 'Dipirona',
      price: '20',
      priceBefore: '10',
      start: '2026-12-01',
      end: '2026-12-31',
      category: '1',
    })
    await chooseImage()
    await button(copy('admin.savePromotion')).trigger('click')

    expect(add).not.toHaveBeenCalled()
  })

  it('creates a promotion with its image, and clears the form only once it is saved', async () => {
    const store = await mountAdmin()
    const add = vi
      .spyOn(store, 'addPromotion')
      .mockResolvedValueOnce(false)
      .mockResolvedValueOnce(true)

    await fillForm({
      name: 'Dipirona',
      price: '9.9',
      priceBefore: '',
      start: '2026-12-01',
      end: '2026-12-31',
      category: '2',
    })
    await wrapper.find('#promotion-prescription').setValue(true)
    await chooseImage()

    expect(wrapper.find('img.img-thumbnail').attributes('src')).toMatch(/^data:image\/png/)

    // A failed save keeps everything the admin typed.
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()
    expect((wrapper.find('#promotion-name').element as HTMLInputElement).value).toBe('Dipirona')

    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(add.mock.calls[1]![0]).toMatchObject({
      name: 'Dipirona',
      dateStart: '2026-12-01T00:00:00',
      dateEnd: '2026-12-31T00:00:00',
      price: 9.9,
      priceBefore: null,
      categoryId: 2,
      requiresPrescription: true,
    })
    expect((wrapper.find('#promotion-name').element as HTMLInputElement).value).toBe('')
    // Never carried over to the next promotion.
    expect((wrapper.find('#promotion-prescription').element as HTMLInputElement).checked).toBe(
      false,
    )
  })

  it('edits a promotion in place, without asking for its image again', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5, { status: 'Draft', imageMissing: true })]
    })
    const update = vi.spyOn(store, 'updatePromotion').mockResolvedValue(true)
    const replace = vi.spyOn(store, 'replaceImage')

    await button(copy('admin.edit')).trigger('click')

    expect(wrapper.find('h5').text()).toBe(copy('admin.editPromotion', { id: 5 }))
    // Offered, not demanded: the picker hides behind a button.
    expect(wrapper.find('#promotion-image').classes()).toContain('d-none')
    expect(button(copy('admin.replaceImage')).exists()).toBe(true)
    expect((wrapper.find('#promotion-publish').element as HTMLInputElement).checked).toBe(false)

    await fillForm({ price: '8.5' })
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(update).toHaveBeenCalledWith(5, expect.objectContaining({ price: 8.5, publish: false }))
    expect(replace).not.toHaveBeenCalled()
    expect(wrapper.find('h5').text()).toBe(copy('admin.newPromotion'))
  })

  // ===============================
  // REPLACE IMAGE
  // ===============================

  it('opens the picker from the button, and sends the new image before the fields', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    const replace = vi.spyOn(store, 'replaceImage').mockResolvedValue(true)
    const update = vi.spyOn(store, 'updatePromotion').mockResolvedValue(true)

    await button(copy('admin.edit')).trigger('click')

    const picker = wrapper.find('#promotion-image').element as HTMLInputElement
    const click = vi.spyOn(picker, 'click').mockImplementation(() => {})
    await button(copy('admin.replaceImage')).trigger('click')
    expect(click).toHaveBeenCalled()

    await chooseImage()
    expect(wrapper.find('img.img-thumbnail').attributes('src')).toMatch(/^data:image\/png/)
    expect(wrapper.text()).toContain(copy('admin.replaceImagePending'))

    await fillForm({ price: '8.5' })
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(replace).toHaveBeenCalledWith(5, expect.any(File))
    expect(update).toHaveBeenCalledWith(5, expect.objectContaining({ price: 8.5 }))
    // If the image were refused after the fields went through, the admin would
    // be left with a half-saved edit and no way to tell which half.
    expect(replace.mock.invocationCallOrder[0]!).toBeLessThan(update.mock.invocationCallOrder[0]!)
    expect(wrapper.find('h5').text()).toBe(copy('admin.newPromotion'))
  })

  it('goes back to the current image on "keep", and then sends none', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    const replace = vi.spyOn(store, 'replaceImage')
    vi.spyOn(store, 'updatePromotion').mockResolvedValue(true)

    await button(copy('admin.edit')).trigger('click')
    await chooseImage()
    await button(copy('admin.keepCurrentImage')).trigger('click')

    expect(wrapper.find('img.img-thumbnail').attributes('src')).toBe('/images/promotions/5.png')
    expect(wrapper.text()).not.toContain(copy('admin.replaceImagePending'))

    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(replace).not.toHaveBeenCalled()
  })

  it('changes nothing when the new image is refused', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    vi.spyOn(store, 'replaceImage').mockImplementation(async () => {
      store.error = 'Formato de imagem inválido. Envie JPEG, PNG ou WebP.'
      return false
    })
    const update = vi.spyOn(store, 'updatePromotion')

    await button(copy('admin.edit')).trigger('click')
    await chooseImage()
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(update).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Formato de imagem inválido')
    expect(wrapper.find('h5').text()).toBe(copy('admin.editPromotion', { id: 5 }))
  })

  it('does not upload the image twice when only the fields failed', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    const replace = vi.spyOn(store, 'replaceImage').mockResolvedValue(true)
    const update = vi
      .spyOn(store, 'updatePromotion')
      .mockResolvedValueOnce(false)
      .mockResolvedValueOnce(true)

    await button(copy('admin.edit')).trigger('click')
    await chooseImage()

    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()
    // Still editing, and the new image already counts as the current one.
    expect(wrapper.find('h5').text()).toBe(copy('admin.editPromotion', { id: 5 }))
    expect(wrapper.text()).not.toContain(copy('admin.replaceImagePending'))

    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(replace).toHaveBeenCalledTimes(1)
    expect(update).toHaveBeenCalledTimes(2)
  })

  it('says a lost image can be restored from the edit itself', async () => {
    await mountAdmin((s) => {
      s.promotions = [promotion(5, { imageMissing: true })]
    })

    await button(copy('admin.edit')).trigger('click')

    expect(wrapper.text()).toContain(copy('admin.imageMissingHint'))
    expect(wrapper.find('img.img-thumbnail').exists()).toBe(false)

    await chooseImage()
    expect(wrapper.text()).not.toContain(copy('admin.imageMissingHint'))
  })

  // ===============================
  // IMAGE SIZE
  // ===============================

  /** Chooses a file that claims the given size, without allocating it. */
  async function chooseOfSize(name: string, size: number) {
    const input = wrapper.find('#promotion-image')
    const file = new File(['png'], name, { type: 'image/png' })
    Object.defineProperty(file, 'size', { value: size })
    Object.defineProperty(input.element, 'files', { value: [file], configurable: true })
    await input.trigger('change')
  }

  const MB = 1024 * 1024

  it('states the limit up front, and refuses a larger file before a byte is sent', async () => {
    // A 12 MB photo straight off a phone: refused on choosing it, not after
    // the phone has spent its data uploading it.
    const store = await mountAdmin()
    const add = vi.spyOn(store, 'addPromotion')

    expect(wrapper.text()).toContain(copy('admin.imageHint', { max: '5' }))

    await chooseOfSize('celular.jpg', 12 * MB)

    expect(wrapper.text()).toContain(copy('admin.imageTooLarge', { size: '12', max: '5' }))
    expect(wrapper.find('img.img-thumbnail').exists()).toBe(false)

    await fillForm({ name: 'Protetor', price: '9.9', start: '2026-12-01', end: '2026-12-31' })
    await fillForm({ category: '1' })
    await button(copy('admin.savePromotion')).trigger('click')
    expect(add).not.toHaveBeenCalled()

    // A file within the limit is taken, and the reason goes away with it.
    await chooseImage()
    expect(wrapper.text()).not.toContain(copy('admin.imageTooLarge', { size: '12', max: '5' }))
  })

  it('keeps the current image when the replacement is too large, and takes one of exactly 5 MB', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    const replace = vi.spyOn(store, 'replaceImage').mockResolvedValue(true)
    vi.spyOn(store, 'updatePromotion').mockResolvedValue(true)

    await button(copy('admin.edit')).trigger('click')
    expect(wrapper.text()).toContain(copy('admin.replaceImageHelp', { max: '5' }))

    // One byte over reads 5,1 MB, never "5 MB, the limit is 5 MB".
    await chooseOfSize('grande.png', 5 * MB + 1)

    expect(wrapper.text()).toContain(copy('admin.imageTooLarge', { size: '5,1', max: '5' }))
    expect(wrapper.find('img.img-thumbnail').attributes('src')).toBe('/images/promotions/5.png')
    expect(wrapper.text()).not.toContain(copy('admin.replaceImagePending'))

    await chooseOfSize('exata.png', 5 * MB)

    expect(wrapper.text()).not.toContain(copy('admin.imageTooLarge', { size: '5,1', max: '5' }))
    expect(wrapper.text()).toContain(copy('admin.replaceImagePending'))

    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()
    expect(replace).toHaveBeenCalledWith(5, expect.objectContaining({ name: 'exata.png' }))
  })

  it('forgets a refused file once the admin moves on', async () => {
    await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })

    await chooseOfSize('grande.png', 9 * MB)
    await button(copy('admin.edit')).trigger('click')
    expect(wrapper.text()).not.toContain(copy('admin.imageTooLarge', { size: '9', max: '5' }))

    await chooseOfSize('grande.png', 9 * MB)
    await button(copy('common.cancel')).trigger('click')
    expect(wrapper.text()).not.toContain(copy('admin.imageTooLarge', { size: '9', max: '5' }))
  })

  it('ignores a file that finished reading after it was dropped', async () => {
    // FileReader answers when it answers; "keep" may come first.
    await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    await button(copy('admin.edit')).trigger('click')

    const readers: FileReader[] = []
    const Original = window.FileReader
    vi.stubGlobal(
      'FileReader',
      class extends Original {
        constructor() {
          super()
          readers.push(this)
        }
        readAsDataURL() {}
      },
    )

    const input = wrapper.find('#promotion-image')
    Object.defineProperty(input.element, 'files', {
      value: [new File(['png'], 'late.png', { type: 'image/png' })],
      configurable: true,
    })
    await input.trigger('change')
    await button(copy('admin.keepCurrentImage')).trigger('click')

    // The read completes only now.
    Object.defineProperty(readers[0]!, 'result', { value: 'data:image/png;base64,TEFURQ==' })
    readers[0]!.onload?.(new ProgressEvent('load') as ProgressEvent<FileReader>)
    await flushPromises()

    expect(wrapper.find('img.img-thumbnail').attributes('src')).toBe('/images/promotions/5.png')
  })

  it('refuses a new promotion with no price, or with no image', async () => {
    // An emptied number input leaves '' behind, not null; '' < 10 is true in
    // JavaScript, and that once let a blank price through to the server.
    const store = await mountAdmin()
    const add = vi.spyOn(store, 'addPromotion')

    await fillForm({ name: 'Dipirona', price: '', start: '2026-12-01', end: '2026-12-31' })
    await fillForm({ category: '1' })
    await button(copy('admin.savePromotion')).trigger('click')
    expect(wrapper.text()).toContain(copy('admin.formInvalid'))

    await fillForm({ price: '9.9' })
    await button(copy('admin.savePromotion')).trigger('click')

    expect(add).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain(copy('admin.formInvalid'))
  })

  it('saves an unticked promotion as a draft', async () => {
    const store = await mountAdmin()
    const add = vi.spyOn(store, 'addPromotion').mockResolvedValue(true)

    await fillForm({ name: 'Rascunho', price: '9.9', start: '2026-12-01', end: '2026-12-31' })
    await fillForm({ category: '1' })
    await wrapper.find('#promotion-publish').setValue(false)
    await chooseImage()
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(add.mock.calls[0]![0]).toMatchObject({ name: 'Rascunho', publish: false })
  })

  it('describes a preview generically until the promotion has a name, and keeps it when the picker is dismissed', async () => {
    await mountAdmin()

    await chooseImage()
    expect(wrapper.find('img.img-thumbnail').attributes('alt')).toBe(copy('admin.image'))

    // Reopening the file dialog and cancelling fires change with no file.
    const input = wrapper.find('#promotion-image')
    Object.defineProperty(input.element, 'files', { value: [], configurable: true })
    await input.trigger('change')
    await fillForm({ name: 'Protetor' })

    expect(wrapper.find('img.img-thumbnail').attributes('alt')).toBe('Protetor')
  })

  it('opens a promotion with no category or an unreadable date with those fields blank', async () => {
    // Rows from before categories existed, or edited by hand: the form must
    // open and ask, not crash or show "Invalid Date".
    await mountAdmin((s) => {
      s.promotions = [
        promotion(5, { categoryId: null as unknown as number, dateEnd: 'not a date' }),
      ]
    })

    await button(copy('admin.edit')).trigger('click')

    // The "choose one" placeholder, which is the option bound to null.
    expect((wrapper.find('#promotion-category').element as HTMLSelectElement).selectedIndex).toBe(0)
    expect((wrapper.find('#promotion-end').element as HTMLInputElement).value).toBe('')
    expect((wrapper.find('#promotion-start').element as HTMLInputElement).value).toBe('2026-01-01')
  })

  it('keeps an edit on its own dates in a zone ahead of UTC', async () => {
    // Seen from New Zealand: 1 January opened as 31 December, and saving stored
    // that, so every edit moved the promotion back a day. Node re-reads TZ when
    // it is assigned, which is what lets this one test stand east of Greenwich.
    const zone = process.env.TZ
    process.env.TZ = 'Pacific/Auckland'

    try {
      // The trap is real in this zone: the old conversion lands on the day before.
      expect(new Date('2026-01-01T00:00:00').toISOString().slice(0, 10)).toBe('2025-12-31')

      const store = await mountAdmin((s) => {
        s.promotions = [
          promotion(5, { dateStart: '2026-01-01T00:00:00', dateEnd: '2026-12-31T00:00:00' }),
        ]
      })
      const update = vi.spyOn(store, 'updatePromotion').mockResolvedValue(true)

      await button(copy('admin.edit')).trigger('click')

      expect((wrapper.find('#promotion-start').element as HTMLInputElement).value).toBe(
        '2026-01-01',
      )
      expect((wrapper.find('#promotion-end').element as HTMLInputElement).value).toBe('2026-12-31')

      await button(copy('admin.savePromotion')).trigger('click')
      await flushPromises()

      // Floating, as the API stores and returns them: no "Z" for it to echo back.
      expect(update).toHaveBeenCalledWith(
        5,
        expect.objectContaining({
          dateStart: '2026-01-01T00:00:00',
          dateEnd: '2026-12-31T00:00:00',
        }),
      )
    } finally {
      if (zone === undefined) delete process.env.TZ
      else process.env.TZ = zone
    }
  })

  it('keeps an edit open when the update fails', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })
    vi.spyOn(store, 'updatePromotion').mockResolvedValue(false)

    await button(copy('admin.edit')).trigger('click')
    await fillForm({ price: '8.5' })
    await button(copy('admin.savePromotion')).trigger('click')
    await flushPromises()

    expect(wrapper.find('h5').text()).toBe(copy('admin.editPromotion', { id: 5 }))
    expect((wrapper.find('#promotion-price').element as HTMLInputElement).value).toBe('8.5')
  })

  it('abandons an edit on cancel', async () => {
    await mountAdmin((s) => {
      s.promotions = [promotion(5)]
    })

    await button(copy('admin.edit')).trigger('click')
    await button(copy('common.cancel')).trigger('click')

    expect(wrapper.find('h5').text()).toBe(copy('admin.newPromotion'))
    expect(wrapper.find('#promotion-image').exists()).toBe(true)
  })

  it("shows the store's error when a save is refused", async () => {
    await mountAdmin((s) => {
      s.error = 'Categoria inválida.'
    })

    expect(wrapper.text()).toContain('Categoria inválida.')
  })

  // ===============================
  // ARCHIVE / REACTIVATE / DUPLICATE
  // ===============================

  it('archives, then refreshes the archive', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(1)]
    })
    vi.spyOn(store, 'archivePromotion').mockResolvedValueOnce(true).mockResolvedValueOnce(false)
    vi.mocked(store.loadArchived).mockClear()

    await button(copy('admin.archive')).trigger('click')
    await flushPromises()
    expect(store.loadArchived).toHaveBeenCalledTimes(1)

    await button(copy('admin.archive')).trigger('click')
    await flushPromises()
    expect(store.loadArchived).toHaveBeenCalledTimes(1)

    await button(copy('admin.refresh')).trigger('click')
    expect(store.loadArchived).toHaveBeenCalledTimes(2)
  })

  it('reactivates and duplicates only once a new window is given', async () => {
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(1)]
      s.archived = [promotion(3, { status: 'Archived' })]
    })
    const reactivate = vi.spyOn(store, 'reactivatePromotion').mockResolvedValue(true)
    const duplicate = vi.spyOn(store, 'duplicatePromotion').mockResolvedValue(true)

    expect(button(copy('admin.reactivate')).attributes('disabled')).toBeDefined()
    expect(button(copy('admin.duplicate')).attributes('disabled')).toBeDefined()

    await wrapper.find('#reactivate-start').setValue('2026-12-01')
    await wrapper.find('#reactivate-end').setValue('2026-12-31')
    await button(copy('admin.reactivate')).trigger('click')
    await flushPromises()

    expect(reactivate).toHaveBeenCalledWith(3, {
      dateStart: '2026-12-01T00:00:00',
      dateEnd: '2026-12-31T00:00:00',
      publish: true,
    })
    // The window is used up: the next action needs its own.
    expect((wrapper.find('#reactivate-start').element as HTMLInputElement).value).toBe('')

    await wrapper.find('#reactivate-start').setValue('2027-01-01')
    await wrapper.find('#reactivate-end').setValue('2027-01-31')
    await button(copy('admin.duplicate')).trigger('click')
    await flushPromises()

    expect(duplicate).toHaveBeenCalledWith(1, expect.objectContaining({ publish: true }))
  })

  it('keeps the new window when a reactivation or a duplicate is refused', async () => {
    // So the admin can correct the dates the API complained about, not retype them.
    const store = await mountAdmin((s) => {
      s.promotions = [promotion(1)]
      s.archived = [promotion(3, { status: 'Archived' })]
    })
    vi.spyOn(store, 'reactivatePromotion').mockResolvedValue(false)
    vi.spyOn(store, 'duplicatePromotion').mockResolvedValue(false)
    vi.mocked(store.loadArchived).mockClear()

    await wrapper.find('#reactivate-start').setValue('2026-12-01')
    await wrapper.find('#reactivate-end').setValue('2026-12-31')

    await button(copy('admin.reactivate')).trigger('click')
    await flushPromises()
    await button(copy('admin.duplicate')).trigger('click')
    await flushPromises()

    expect((wrapper.find('#reactivate-start').element as HTMLInputElement).value).toBe('2026-12-01')
    expect((wrapper.find('#reactivate-end').element as HTMLInputElement).value).toBe('2026-12-31')
    expect(store.loadArchived).not.toHaveBeenCalled()
  })

  // ===============================
  // BROADCAST
  // ===============================

  it('writes the "ending soon" broadcast for WhatsApp, with no recipient', async () => {
    useSettingsStore().settings.storeName = 'Loja de Teste'
    await mountAdmin((s) => {
      s.promotions = [
        promotion(1, { name: 'Hoje', dateEnd: endingIn(0) }),
        promotion(2, { name: 'Amanha', dateEnd: endingIn(1), priceBefore: null }),
        promotion(3, { name: 'Semana', dateEnd: endingIn(4) }),
        promotion(4, { name: 'Longe', dateEnd: endingIn(40) }),
      ]
    })

    const link = wrapper.find('a.btn-success')
    const text = decodeURIComponent(link.attributes('href')!.split('text=')[1]!)

    expect(link.text()).toContain(copy('admin.broadcastEndingSoon', { count: 3 }))
    expect(text).toContain('Loja de Teste')
    expect(text).toContain('Hoje')
    expect(text).toContain('Amanha')
    expect(text).toContain('Semana')
    expect(text).not.toContain('Longe')
  })

  // ===============================
  // CATEGORIES
  // ===============================

  it('adds, renames and deletes categories, and shows why the API refused', async () => {
    await mountAdmin()
    categoriesApi.createCategory
      .mockResolvedValueOnce({ id: 3, name: 'Bebês' })
      .mockRejectedValueOnce({ response: { data: 'Já existe uma categoria chamada "Higiene".' } })
    categoriesApi.renameCategory.mockResolvedValue({ id: 1, name: 'Genéricos' })
    categoriesApi.deleteCategory
      .mockRejectedValueOnce({ response: { data: 'Categoria em uso por 3 promoções.' } })
      .mockResolvedValueOnce(undefined)

    await wrapper.find('#new-category').setValue('Bebês')
    await wrapper.find('#new-category').trigger('keyup.enter')
    await flushPromises()
    expect(categoriesApi.createCategory).toHaveBeenCalledWith('Bebês')
    expect((wrapper.find('#new-category').element as HTMLInputElement).value).toBe('')

    await wrapper.find('#new-category').setValue('Higiene')
    await button(copy('admin.add')).trigger('click')
    await flushPromises()
    expect(wrapper.find('.alert-danger').text()).toContain('Já existe')

    const renameButtons = () =>
      wrapper.findAll('button').filter((b) => b.text() === copy('admin.rename'))
    expect(renameButtons()[0]!.attributes('disabled')).toBeDefined()
    await wrapper.findAll('input[aria-label]')[0]!.setValue('Genéricos')
    await renameButtons()[0]!.trigger('click')
    await flushPromises()
    expect(categoriesApi.renameCategory).toHaveBeenCalledWith(1, 'Genéricos')

    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true)
    const deleteButtons = () =>
      wrapper.findAll('button').filter((b) => b.text() === copy('admin.deleteCategory'))

    await deleteButtons()[1]!.trigger('click')
    expect(categoriesApi.deleteCategory).not.toHaveBeenCalled()

    await deleteButtons()[1]!.trigger('click')
    await flushPromises()
    expect(wrapper.find('.alert-danger').text()).toContain('em uso')

    await deleteButtons()[1]!.trigger('click')
    await flushPromises()
    expect(categoriesApi.deleteCategory).toHaveBeenLastCalledWith(2)
    expect(confirm).toHaveBeenCalledTimes(3)
  })

  it('sends nothing for a blank category name, even by Enter', async () => {
    // The Add button is disabled for it; Enter on the field is not.
    await mountAdmin()

    await wrapper.find('#new-category').setValue('   ')
    await wrapper.find('#new-category').trigger('keyup.enter')
    await flushPromises()

    expect(categoriesApi.createCategory).not.toHaveBeenCalled()
  })

  it('falls back to a generic message when a category change fails without one', async () => {
    await mountAdmin()
    categoriesApi.renameCategory.mockRejectedValue(new Error('offline'))

    await wrapper.findAll('input[aria-label]')[0]!.setValue('Outro nome')
    await wrapper
      .findAll('button')
      .find((b) => b.text() === copy('admin.rename'))!
      .trigger('click')
    await flushPromises()

    expect(wrapper.find('.alert-danger').text()).toBe(copy('admin.saveFailed'))
  })

  // ===============================
  // SESSION
  // ===============================

  it('signs out server-side and returns to the login', async () => {
    await mountAdmin()
    const logout = vi.spyOn(useAuthStore(), 'logout').mockResolvedValue()

    await button(copy('admin.logout')).trigger('click')
    await flushPromises()

    expect(logout).toHaveBeenCalled()
    expect(router.currentRoute.value.path).toBe('/login')
  })
})
