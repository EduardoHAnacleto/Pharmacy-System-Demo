<template>
  <section class="py-4">
    <div class="container">
      <!-- HEADER: wraps, so the title and the three buttons never push an
           iPhone-wide screen sideways (they needed 393 px of its 390). -->
      <div class="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-4">
        <h3 class="mb-0">{{ t('admin.title') }}</h3>
        <div class="d-flex flex-wrap gap-2">
          <RouterLink class="btn btn-outline-primary btn-sm" to="/admin/insights">
            {{ t('nav.insights') }}
          </RouterLink>
          <RouterLink class="btn btn-outline-primary btn-sm" to="/admin/settings">
            {{ t('nav.settings') }}
          </RouterLink>
          <button class="btn btn-outline-danger btn-sm" @click="logout">
            {{ t('admin.logout') }}
          </button>
        </div>
      </div>

      <!-- FORM -->
      <div class="card mb-4">
        <div class="card-body">
          <h5 class="mb-3">
            {{ editingId ? t('admin.editPromotion', { id: editingId }) : t('admin.newPromotion') }}
          </h5>

          <div class="row">
            <div class="col-md-6 mb-2">
              <label class="form-label small" for="promotion-name">
                {{ t('admin.promotionName') }}
              </label>
              <input id="promotion-name" class="form-control" v-model="form.name" maxlength="100" />
            </div>

            <div class="col-md-6 mb-2">
              <label class="form-label small" for="promotion-category">
                {{ t('admin.category') }}
              </label>
              <select id="promotion-category" class="form-select" v-model="form.categoryId">
                <option :value="null" disabled>{{ t('common.select') }}</option>
                <option v-for="category in categories" :key="category.id" :value="category.id">
                  {{ category.name }}
                </option>
              </select>
            </div>

            <div class="col-md-3 mb-2">
              <label class="form-label small" for="promotion-price">{{ t('admin.price') }}</label>
              <input
                id="promotion-price"
                type="number"
                step="0.01"
                min="0"
                class="form-control"
                v-model.number="form.price"
              />
            </div>

            <div class="col-md-3 mb-2">
              <label class="form-label small" for="promotion-price-before">
                {{ t('admin.priceBefore') }}
              </label>
              <input
                id="promotion-price-before"
                type="number"
                step="0.01"
                min="0"
                class="form-control"
                v-model.number="form.priceBefore"
              />
            </div>

            <div class="col-md-3 mb-2">
              <label class="form-label small" for="promotion-start">
                {{ t('admin.dateStart') }}
              </label>
              <input
                id="promotion-start"
                type="date"
                class="form-control"
                v-model="form.dateStart"
              />
            </div>

            <div class="col-md-3 mb-2">
              <label class="form-label small" for="promotion-end">{{ t('admin.dateEnd') }}</label>
              <input id="promotion-end" type="date" class="form-control" v-model="form.dateEnd" />
            </div>

            <!--
              Required to create, optional to edit. While editing, the picker
              sits behind a button: the current image is already chosen, and a
              bare "no file selected" box read as if it had been lost. The new
              file is sent on Save and dropped on Cancel, like every other field.
            -->
            <div class="col-md-6 mb-2">
              <label v-if="!editingId" class="form-label small" for="promotion-image">
                {{ t('admin.image') }}
              </label>
              <input
                id="promotion-image"
                ref="imageInput"
                :key="imageInputKey"
                type="file"
                accept="image/*"
                class="form-control"
                :class="{ 'd-none': editingId }"
                @change="handleImageUpload"
              />

              <template v-if="editingId">
                <div class="d-flex flex-wrap align-items-center gap-2">
                  <button
                    type="button"
                    class="btn btn-outline-secondary btn-sm"
                    @click="imageInput?.click()"
                  >
                    {{ t('admin.replaceImage') }}
                  </button>
                  <button
                    v-if="imageFile"
                    type="button"
                    class="btn btn-link btn-sm"
                    @click="keepCurrentImage"
                  >
                    {{ t('admin.keepCurrentImage') }}
                  </button>
                </div>
                <small v-if="imageFile" class="form-text text-muted d-block">
                  {{ t('admin.replaceImagePending') }}
                </small>
                <small v-else-if="editingImage.missing" class="form-text text-warning d-block">
                  {{ t('admin.imageMissingHint') }}
                </small>
                <small v-else class="form-text text-muted d-block">
                  {{ t('admin.replaceImageHelp', { max: maxImageMegabytes }) }}
                </small>
              </template>
              <small v-else class="form-text text-muted d-block">
                {{ t('admin.imageHint', { max: maxImageMegabytes }) }}
              </small>

              <!-- Said before the upload, not after: see utils/imageUpload. -->
              <small v-if="imageError" class="form-text text-danger d-block" role="alert">
                {{ imageError }}
              </small>
            </div>

            <div class="col-md-6 mb-2 d-flex align-items-center">
              <img
                v-if="imagePreview"
                :src="imagePreview"
                :alt="form.name || t('admin.image')"
                class="img-thumbnail"
                style="max-height: 400px"
              />
            </div>
          </div>

          <div class="form-check my-2">
            <input
              id="promotion-publish"
              class="form-check-input"
              type="checkbox"
              v-model="form.publish"
            />
            <label class="form-check-label" for="promotion-publish">{{ t('admin.publish') }}</label>
          </div>

          <!--
            Marks the item as prescription-only. Nothing enforces it — the order
            still leaves through WhatsApp, where a pharmacist handles it — but
            the storefront then says so on the card and again in the basket,
            instead of putting the same "Adicionar" button on an antibiotic and
            a bar of soap.
          -->
          <div class="form-check my-2">
            <input
              id="promotion-prescription"
              class="form-check-input"
              type="checkbox"
              v-model="form.requiresPrescription"
            />
            <label class="form-check-label" for="promotion-prescription">
              {{ t('admin.requiresPrescription') }}
            </label>
          </div>

          <div class="d-flex gap-2 mt-2">
            <button class="btn btn-success" @click="submit">
              {{ t('admin.savePromotion') }}
            </button>
            <button v-if="editingId" class="btn btn-outline-secondary" @click="cancelEdit">
              {{ t('common.cancel') }}
            </button>
          </div>

          <div v-if="formError" class="alert alert-danger mt-3">
            {{ t('admin.formInvalid') }}
          </div>

          <div v-if="requestError" class="alert alert-danger mt-3">
            {{ requestError }}
          </div>
        </div>
      </div>

      <!-- MISSING IMAGES -->
      <div v-if="missingImageCount > 0" class="alert alert-warning">
        {{ t('admin.missingImages', { count: missingImageCount }) }}
      </div>

      <!-- LIST -->
      <div class="card mb-4">
        <div class="card-body">
          <div class="d-flex flex-wrap align-items-center gap-2 mb-3">
            <h5 class="m-0">{{ t('admin.registered') }}</h5>

            <!-- BROADCAST -->
            <!--
              The countdown the storefront already computes, asked from the other
              side of the counter: what is worth telling customers today. It
              opens WhatsApp with the message written and no recipient, so the
              shopkeeper chooses the contact, group or list themselves.
            -->
            <a
              v-if="endingSoon.length > 0"
              class="btn btn-sm btn-success ms-auto"
              :href="broadcastHref"
              target="_blank"
              rel="noopener"
            >
              <i class="bi bi-whatsapp me-1" aria-hidden="true"></i>
              {{ t('admin.broadcastEndingSoon', { count: endingSoon.length }) }}
            </a>
          </div>

          <div class="table-responsive">
            <table class="table table-striped align-middle">
              <thead>
                <tr>
                  <th>{{ t('admin.promotionName') }}</th>
                  <th>{{ t('admin.price') }}</th>
                  <th>{{ t('admin.validity') }}</th>
                  <th>{{ t('admin.status') }}</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="p in promotions" :key="p.id">
                  <td>
                    {{ p.name }}
                    <span v-if="p.imageMissing" class="badge bg-warning text-dark ms-1">
                      {{ t('admin.noImage') }}
                    </span>
                    <span v-if="p.sourcePromotionId" class="badge bg-light text-dark ms-1">
                      {{ t('admin.reactivatedFrom', { id: p.sourcePromotionId }) }}
                    </span>
                  </td>
                  <td>{{ formatMoney(p.price) }}</td>
                  <td>{{ formatDate(p.dateStart) }} — {{ formatDate(p.dateEnd) }}</td>
                  <td>
                    <span class="badge" :class="STATUS_BADGE_CLASS[p.status]">
                      {{ t(`admin.statusLabel.${p.status}`) }}
                    </span>
                  </td>
                  <td class="text-end">
                    <div class="d-flex gap-1 justify-content-end">
                      <button class="btn btn-sm btn-outline-primary" @click="startEdit(p)">
                        {{ t('admin.edit') }}
                      </button>
                      <button
                        class="btn btn-sm btn-outline-secondary"
                        :disabled="!hasNewWindow"
                        :title="hasNewWindow ? undefined : t('admin.windowRequired')"
                        @click="duplicate(p.id)"
                      >
                        {{ t('admin.duplicate') }}
                      </button>
                      <!-- Archive, not delete: the row and its image survive so the
                           promotion can be run again later. -->
                      <button class="btn btn-sm btn-outline-danger" @click="archive(p.id)">
                        {{ t('admin.archive') }}
                      </button>
                    </div>
                  </td>
                </tr>
                <tr v-if="promotions.length === 0">
                  <td colspan="5" class="text-muted text-center">{{ t('admin.noPromotions') }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <!-- ARCHIVED LIBRARY -->
      <div class="card mb-4">
        <div class="card-body">
          <div class="d-flex justify-content-between align-items-center mb-3">
            <h5 class="mb-0">{{ t('admin.archivedTitle') }}</h5>
            <button class="btn btn-sm btn-outline-primary" @click="loadArchived">
              {{ t('admin.refresh') }}
            </button>
          </div>

          <p class="text-muted small">{{ t('admin.archivedIntro') }}</p>

          <div class="table-responsive">
            <table class="table table-sm align-middle">
              <thead>
                <tr>
                  <th></th>
                  <th>{{ t('admin.promotionName') }}</th>
                  <th>{{ t('admin.price') }}</th>
                  <th>{{ t('admin.archivedAt') }}</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="p in archived" :key="p.id">
                  <td style="width: 64px">
                    <img
                      v-if="!p.imageMissing"
                      :src="p.imageUrl"
                      :alt="p.name"
                      class="img-thumbnail"
                      style="max-height: 48px"
                    />
                    <span v-else class="badge bg-warning text-dark">{{ t('admin.noImage') }}</span>
                  </td>
                  <td>{{ p.name }}</td>
                  <td>{{ formatMoney(p.price) }}</td>
                  <td>{{ formatDate(p.archivedAt) }}</td>
                  <td class="text-end">
                    <button
                      class="btn btn-sm btn-success"
                      :disabled="!hasNewWindow"
                      @click="reactivate(p.id)"
                    >
                      {{ t('admin.reactivate') }}
                    </button>
                  </td>
                </tr>
                <tr v-if="archived.length === 0">
                  <td colspan="5" class="text-muted text-center">{{ t('admin.noArchived') }}</td>
                </tr>
              </tbody>
            </table>
          </div>

          <div class="row g-2 align-items-end">
            <div class="col-md-4">
              <label class="form-label small" for="reactivate-start">
                {{ t('admin.newDateStart') }}
              </label>
              <input
                id="reactivate-start"
                type="date"
                class="form-control"
                v-model="reactivateDates.start"
              />
            </div>
            <div class="col-md-4">
              <label class="form-label small" for="reactivate-end">
                {{ t('admin.newDateEnd') }}
              </label>
              <input
                id="reactivate-end"
                type="date"
                class="form-control"
                v-model="reactivateDates.end"
              />
            </div>
            <div class="col-md-4 text-muted small">{{ t('admin.windowRequired') }}</div>
          </div>
        </div>
      </div>

      <!-- CATEGORIES -->
      <div class="card">
        <div class="card-body">
          <h5 class="mb-3">{{ t('admin.categoriesTitle') }}</h5>
          <p class="text-muted small">{{ t('admin.categoriesIntro') }}</p>

          <div v-if="categoryError" class="alert alert-danger">{{ categoryError }}</div>

          <div class="row g-2 align-items-end mb-3">
            <div class="col-md-6">
              <label class="form-label small" for="new-category">
                {{ t('admin.newCategory') }}
              </label>
              <input
                id="new-category"
                v-model="newCategoryName"
                class="form-control"
                maxlength="30"
                @keyup.enter="addCategory"
              />
            </div>
            <div class="col-md-3">
              <button
                class="btn btn-primary w-100"
                :disabled="newCategoryName.trim().length === 0"
                @click="addCategory"
              >
                {{ t('admin.add') }}
              </button>
            </div>
          </div>

          <ul class="list-group">
            <li
              v-for="category in categories"
              :key="category.id"
              class="list-group-item d-flex align-items-center gap-2"
            >
              <input
                v-model="categoryDrafts[category.id]"
                class="form-control form-control-sm"
                maxlength="30"
                :aria-label="t('admin.category')"
              />
              <button
                class="btn btn-sm btn-outline-primary"
                :disabled="!isRenamed(category)"
                @click="rename(category)"
              >
                {{ t('admin.rename') }}
              </button>
              <button class="btn btn-sm btn-outline-danger" @click="remove(category)">
                {{ t('admin.deleteCategory') }}
              </button>
            </li>
            <li v-if="categories.length === 0" class="list-group-item text-muted text-center">
              {{ t('admin.noCategories') }}
            </li>
          </ul>
        </div>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { ref, reactive, computed, onMounted } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { usePromotionsStore } from '@/stores/promotions'
import type { PromotionCreatePayload, PromotionUpdatePayload } from '@/stores/promotions'
import { useAuthStore } from '@/stores/auth'
import {
  createCategory,
  deleteCategory,
  getAdminCategories,
  renameCategory,
  type Category,
} from '@/services/itemPromotionService'
import { formatDate, formatMoney } from '@/utils/format'
import { fromDateInput, toDateInput } from '@/utils/floatingDate'
import { MAX_IMAGE_BYTES, megabytes } from '@/utils/imageUpload'
import { discountOf } from '@/utils/promotionPricing'
import { broadcastLink, endingSoonForBroadcast } from '@/utils/promotionBroadcast'
import { useSettingsStore } from '@/stores/settings'
import { STATUS_BADGE_CLASS, type ItemPromotion } from '@/types/itemPromotion'

/* ======================
   ROUTER / STORE
====================== */
const { t, locale } = useI18n()
const router = useRouter()
const promotionsStore = usePromotionsStore()
const authStore = useAuthStore()
const settings = useSettingsStore()

/* ======================
   FORM STATE
====================== */
const form = reactive({
  name: '',
  price: null as number | null,
  priceBefore: null as number | null,
  dateStart: '',
  dateEnd: '',
  publish: true,
  requiresPrescription: false,
  categoryId: null as number | null,
})

const editingId = ref<number | null>(null)
const formError = ref(false)

/* ======================
   IMAGE STATE
====================== */
const imageFile = ref<File | null>(null)
const imagePreview = ref<string | undefined>(undefined)

/** The picker, opened by the "change image" button while editing. */
const imageInput = ref<HTMLInputElement | null>(null)

/**
 * Bumped to remount the picker: a file input's value cannot be set, only
 * cleared by replacing the element, and a stale file name after a save or a
 * "keep the current one" reads as if that file were still pending.
 */
const imageInputKey = ref(0)

/** The image the promotion being edited has now, to return to on "keep". */
const editingImage = ref<{ url: string | undefined; missing: boolean }>({
  url: undefined,
  missing: false,
})

/** Why the last file chosen was not taken, or null. */
const imageError = ref<string | null>(null)

const maxImageMegabytes = computed(() => megabytes(MAX_IMAGE_BYTES, locale.value))

/* ======================
   DATA
====================== */
const categories = ref<Category[]>([])
const promotions = computed(() => promotionsStore.promotions)
const archived = computed(() => promotionsStore.archived)
const missingImageCount = computed(() => promotionsStore.missingImageCount)

/* ======================
   BROADCAST

   The same final-week window the storefront marks on a card, asked from behind
   the counter: what is worth sending to customers today. Selection lives in
   utils with its own tests; the wording is assembled here, where the shop's
   locale and the translations are.
====================== */
const endingSoon = computed(() => endingSoonForBroadcast(promotions.value))

const broadcastHref = computed(() => {
  const lines = endingSoon.value.map(({ promotion, daysLeft }) => {
    const price = formatMoney(promotion.price)
    const discount = discountOf(promotion.price, promotion.priceBefore)

    const priceText = discount
      ? t('admin.broadcastLineDiscounted', {
          was: formatMoney(promotion.priceBefore as number),
          now: price,
          percent: discount.percent,
        })
      : price

    return t('admin.broadcastLine', {
      name: promotion.name,
      price: priceText,
      deadline: broadcastDeadline(daysLeft),
    })
  })

  const message = [
    t('admin.broadcastHeading', { store: settings.settings.storeName }),
    '',
    ...lines,
  ].join('\n')

  return broadcastLink(message)
})

function broadcastDeadline(days: number): string {
  if (days === 0) return t('product.endingToday').toLocaleLowerCase(settings.settings.locale)
  if (days === 1) return t('product.endingTomorrow').toLocaleLowerCase(settings.settings.locale)

  return t('product.daysLeft', { count: days }).toLocaleLowerCase(settings.settings.locale)
}
const requestError = computed(() => promotionsStore.error)

/* ======================
   REACTIVATION / DUPLICATION
====================== */
const reactivateDates = ref({ start: '', end: '' })

const hasNewWindow = computed(
  () => reactivateDates.value.start !== '' && reactivateDates.value.end !== '',
)

/* ======================
   IMAGE
====================== */
function handleImageUpload(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return

  if (file.size > MAX_IMAGE_BYTES) {
    // Refused here, before a byte is sent; whatever was chosen before stays.
    imageError.value = t('admin.imageTooLarge', {
      size: megabytes(file.size, locale.value),
      max: maxImageMegabytes.value,
    })
    imageInputKey.value++
    return
  }

  imageError.value = null
  imageFile.value = file

  const reader = new FileReader()
  reader.onload = () => {
    // A file dropped or replaced before it finished reading must not land.
    if (imageFile.value === file) imagePreview.value = reader.result as string
  }
  reader.readAsDataURL(file)
}

/** Drops the file chosen while editing, back to the promotion's own image. */
function keepCurrentImage() {
  imageError.value = null
  imageFile.value = null
  imagePreview.value = editingImage.value.url
  imageInputKey.value++
}

/* ======================
   VALIDATION
====================== */
/**
 * The original price, or null when the field is left blank.
 *
 * Blanking a number input under `v-model.number` yields '' rather than null,
 * so both spellings of "not given" collapse to null here. Absent is a
 * legitimate answer: the item is then sold at `price` alone.
 */
const priceBefore = computed<number | null>(() =>
  typeof form.priceBefore === 'number' && Number.isFinite(form.priceBefore)
    ? form.priceBefore
    : null,
)

/**
 * The price, or null when the box is empty.
 *
 * The same trap priceBefore above was written for: clearing a `v-model.number`
 * input leaves '', not null, so a bare `form.price === null` let an empty price
 * through. The comparison below then coerced `'' < 10` to `0 < 10` and reported
 * the form as valid, so submit fired and the server rejected `price=` — a
 * request error where the form should simply have said what was missing.
 */
const price = computed<number | null>(() =>
  typeof form.price === 'number' && Number.isFinite(form.price) ? form.price : null,
)

const isFormValid = computed(() => {
  if (
    !form.name ||
    price.value === null ||
    form.categoryId === null ||
    !form.dateStart ||
    !form.dateEnd
  ) {
    return false
  }

  // An image is required to create, but not to edit: an edit without a new
  // file keeps the promotion's current image.
  if (!editingId.value && !imageFile.value) return false

  // Only a supplied original price has to be a real discount.
  return priceBefore.value === null || price.value < priceBefore.value
})

/* ======================
   ACTIONS
====================== */
async function submit() {
  formError.value = false

  if (!isFormValid.value) {
    formError.value = true
    return
  }

  const saved = editingId.value ? await saveEdit(editingId.value) : await create()

  // Only clear the form when the promotion actually reached the server,
  // otherwise a failed save silently discards everything the user typed.
  if (saved) resetForm()
}

async function create() {
  const payload: PromotionCreatePayload = {
    name: form.name,
    price: form.price!,
    priceBefore: priceBefore.value,
    image: imageFile.value!,
    dateStart: fromDateInput(form.dateStart),
    dateEnd: fromDateInput(form.dateEnd),
    publish: form.publish,
    categoryId: form.categoryId!,
    productType: 'default',
    requiresPrescription: form.requiresPrescription,
  }

  return promotionsStore.addPromotion(payload)
}

async function saveEdit(id: number) {
  // The image first. Refused, and nothing has changed yet: the admin picks
  // another file. Accepted, and it is no longer pending, so if the fields fail
  // after it, saving again sends only the fields.
  if (imageFile.value) {
    if (!(await promotionsStore.replaceImage(id, imageFile.value))) return false

    imageFile.value = null
    editingImage.value = { url: imagePreview.value, missing: false }
  }

  const payload: PromotionUpdatePayload = {
    name: form.name,
    price: form.price!,
    priceBefore: priceBefore.value,
    dateStart: fromDateInput(form.dateStart),
    dateEnd: fromDateInput(form.dateEnd),
    publish: form.publish,
    categoryId: form.categoryId!,
    productType: 'default',
    requiresPrescription: form.requiresPrescription,
  }

  return promotionsStore.updatePromotion(id, payload)
}

/**
 * Loads a promotion into the form.
 *
 * Correcting a wrong price used to mean archiving and recreating, which lost the
 * promotion's own history and forced a re-upload of the image.
 */
function startEdit(promotion: ItemPromotion) {
  editingId.value = promotion.id

  form.name = promotion.name
  form.price = promotion.price
  form.priceBefore = promotion.priceBefore
  // As written, never through Date: see utils/floatingDate.
  form.dateStart = toDateInput(promotion.dateStart)
  form.dateEnd = toDateInput(promotion.dateEnd)
  form.publish = promotion.status !== 'Draft'
  form.categoryId = promotion.categoryId ?? null
  form.requiresPrescription = promotion.requiresPrescription

  editingImage.value = {
    url: promotion.imageMissing ? undefined : promotion.imageUrl,
    missing: promotion.imageMissing,
  }
  imageFile.value = null
  imagePreview.value = editingImage.value.url
  imageInputKey.value++
  imageError.value = null

  window.scrollTo({ top: 0, behavior: 'smooth' })
}

function cancelEdit() {
  resetForm()
}

async function archive(id: number) {
  if (await promotionsStore.archivePromotion(id)) {
    await promotionsStore.loadArchived()
  }
}

async function loadArchived() {
  await promotionsStore.loadArchived()
}

async function reactivate(id: number) {
  const payload = windowPayload()
  if (!payload) return

  if (await promotionsStore.reactivatePromotion(id, payload)) {
    reactivateDates.value = { start: '', end: '' }
    await promotionsStore.loadArchived()
  }
}

async function duplicate(id: number) {
  const payload = windowPayload()
  if (!payload) return

  if (await promotionsStore.duplicatePromotion(id, payload)) {
    reactivateDates.value = { start: '', end: '' }
  }
}

function windowPayload() {
  const { start, end } = reactivateDates.value
  if (!start || !end) return null

  return {
    dateStart: fromDateInput(start),
    dateEnd: fromDateInput(end),
    publish: true,
  }
}

/* ======================
   CATEGORIES
====================== */
const newCategoryName = ref('')
const categoryDrafts = reactive<Record<number, string>>({})
const categoryError = ref<string | null>(null)

function isRenamed(category: Category): boolean {
  const draft = categoryDrafts[category.id]?.trim() ?? ''

  return draft.length > 0 && draft !== category.name
}

async function addCategory() {
  const name = newCategoryName.value.trim()
  if (!name) return

  categoryError.value = null

  try {
    await createCategory(name)
    newCategoryName.value = ''
    await loadCategories()
  } catch (err) {
    categoryError.value = describe(err)
  }
}

async function rename(category: Category) {
  categoryError.value = null

  try {
    await renameCategory(category.id, categoryDrafts[category.id]!.trim())
    await loadCategories()
  } catch (err) {
    categoryError.value = describe(err)
  }
}

async function remove(category: Category) {
  if (!window.confirm(t('admin.confirmDeleteCategory', { name: category.name }))) return

  categoryError.value = null

  try {
    await deleteCategory(category.id)
    await loadCategories()
  } catch (err) {
    // The API refuses to delete a category still in use and says how many
    // promotions are in the way, which is exactly what the operator needs.
    categoryError.value = describe(err)
  }
}

async function loadCategories() {
  try {
    categories.value = await getAdminCategories()

    for (const category of categories.value) {
      categoryDrafts[category.id] = category.name
    }
  } catch {
    // The promotion form stays unusable without a category, and requestError
    // already reports save failures; nothing useful to add here.
    categories.value = []
  }
}

function describe(err: unknown): string {
  const data = (err as { response?: { data?: unknown } }).response?.data

  return typeof data === 'string' && data.length > 0 ? data : t('admin.saveFailed')
}

/* ======================
   RESET
====================== */
function resetForm() {
  editingId.value = null
  formError.value = false

  form.name = ''
  form.price = null
  form.priceBefore = null
  form.dateStart = ''
  form.dateEnd = ''
  form.publish = true
  form.categoryId = null
  // Back to false, never carried over: a new promotion inheriting the last
  // one's prescription flag is how a shampoo ends up marked prescription-only.
  form.requiresPrescription = false

  imageFile.value = null
  imagePreview.value = undefined
  imageInputKey.value++
  imageError.value = null
  editingImage.value = { url: undefined, missing: false }
}

/* ======================
   LOGOUT
====================== */
async function logout() {
  // Revokes the refresh token server-side as well, so the cookie cannot be
  // replayed for a new session.
  await authStore.logout()
  router.push('/login')
}

/* ======================
   LIFECYCLE
====================== */
onMounted(async () => {
  promotionsStore.loadPromotions()
  promotionsStore.loadArchived()
  promotionsStore.loadMissingImageCount()

  await loadCategories()
})
</script>
