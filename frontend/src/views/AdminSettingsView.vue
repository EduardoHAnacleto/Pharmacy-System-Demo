<template>
  <section class="py-4">
    <div class="container">
      <!-- HEADER -->
      <div class="d-flex justify-content-between align-items-center mb-3">
        <h3 class="mb-0">{{ t('admin.settingsTitle') }}</h3>
        <RouterLink class="btn btn-outline-secondary btn-sm" to="/admin">
          {{ t('common.back') }}
        </RouterLink>
      </div>

      <p class="text-muted">{{ t('admin.settingsIntro') }}</p>

      <div v-if="error" class="alert alert-danger">{{ error }}</div>
      <div v-if="saved" class="alert alert-success">{{ t('admin.saved') }}</div>

      <form @submit.prevent="save">
        <!-- IDENTITY -->
        <div class="card mb-3">
          <div class="card-body row g-3">
            <h5 class="mb-0">{{ t('admin.identity') }}</h5>

            <div class="col-md-6">
              <label class="form-label" for="store-name">{{ t('admin.storeName') }}</label>
              <input
                id="store-name"
                v-model="form.storeName"
                class="form-control"
                maxlength="100"
                required
              />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="tagline">{{ t('admin.tagline') }}</label>
              <input id="tagline" v-model="taglineInput" class="form-control" maxlength="200" />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="logo-url">{{ t('admin.logoUrl') }}</label>
              <input id="logo-url" v-model="logoInput" class="form-control" maxlength="255" />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="hero-image-url">{{ t('admin.heroImageUrl') }}</label>
              <!-- The API's rule, checked here first so the mistake is pointed at
                   on its own field rather than in the banner at the top. The
                   title is what the browser adds to its own "match the requested
                   format", which on its own does not say which format. -->
              <input
                id="hero-image-url"
                v-model="heroImageInput"
                class="form-control"
                maxlength="255"
                pattern="\s*(/(?!/)|https?://).*"
                :title="t('admin.heroImageFormat')"
                aria-describedby="hero-image-hint"
                @change="previewHeroImage"
              />
              <small id="hero-image-hint" class="form-text">{{ t('admin.heroImageHint') }}</small>

              <!--
                Sent the moment it is chosen, and its address written into the
                field above - the form then saves it with everything else, so a
                picture uploaded and thought better of changes nothing until
                Save. Only the three formats the API keeps: a phone then offers
                its photos in one of them.

                The preview has the hero's own 4:3 crop, so what is cut off here
                is what the storefront cuts off.
              -->
              <div class="d-flex flex-wrap align-items-center gap-2 mt-2">
                <input
                  id="hero-image-file"
                  ref="heroFileInput"
                  :key="heroFileKey"
                  type="file"
                  accept="image/jpeg,image/png,image/webp"
                  class="d-none"
                  @change="uploadHeroImage"
                />
                <button
                  type="button"
                  class="btn btn-outline-secondary btn-sm"
                  :disabled="heroUploading"
                  @click="heroFileInput?.click()"
                >
                  {{ heroUploading ? t('admin.heroImageUploading') : t('admin.heroImageUpload') }}
                </button>
                <img
                  v-if="heroPreview"
                  class="hero-preview"
                  :src="heroPreview"
                  :alt="t('admin.heroImagePreview')"
                  width="96"
                  height="72"
                  @error="heroPreviewBroken = heroPreview"
                />
              </div>
              <small v-if="heroUploadError" class="form-text text-danger d-block" role="alert">
                {{ heroUploadError }}
              </small>
              <small v-else-if="heroUploaded" class="form-text text-muted d-block" role="status">
                {{ t('admin.heroImageUploaded') }}
              </small>
            </div>

            <div class="col-md-3">
              <label class="form-label" for="primary-color">{{ t('admin.primaryColor') }}</label>
              <input
                id="primary-color"
                v-model="form.primaryColor"
                type="color"
                class="form-control form-control-color"
              />
            </div>

            <div class="col-md-3">
              <label class="form-label" for="secondary-color">{{
                t('admin.secondaryColor')
              }}</label>
              <input
                id="secondary-color"
                v-model="form.secondaryColor"
                type="color"
                class="form-control form-control-color"
              />
            </div>
          </div>
        </div>

        <!-- LOCATION -->
        <div class="card mb-3">
          <div class="card-body row g-3">
            <h5 class="mb-0">{{ t('admin.location') }}</h5>

            <div class="col-md-6">
              <label class="form-label" for="address">{{ t('admin.address') }}</label>
              <input id="address" v-model="addressInput" class="form-control" maxlength="200" />
            </div>

            <div class="col-md-3">
              <label class="form-label" for="settings-city">{{ t('admin.city') }}</label>
              <input id="settings-city" v-model="cityInput" class="form-control" maxlength="100" />
            </div>

            <div class="col-md-3">
              <label class="form-label" for="country">{{ t('admin.countryCode') }}</label>
              <input
                id="country"
                v-model="form.countryCode"
                class="form-control text-uppercase"
                maxlength="2"
                required
              />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="time-zone">{{ t('admin.timeZone') }}</label>
              <input id="time-zone" v-model="form.timeZone" class="form-control" required />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="map-query">{{ t('admin.mapQuery') }}</label>
              <input id="map-query" v-model="mapInput" class="form-control" maxlength="200" />
            </div>
          </div>
        </div>

        <!-- CONTACT -->
        <div class="card mb-3">
          <div class="card-body row g-3">
            <h5 class="mb-0">{{ t('admin.contact') }}</h5>

            <div class="col-md-4">
              <label class="form-label" for="settings-phone">{{ t('admin.phone') }}</label>
              <input id="settings-phone" v-model="phoneInput" class="form-control" maxlength="30" />
            </div>

            <div class="col-md-4">
              <label class="form-label" for="whatsapp">{{ t('admin.whatsAppNumber') }}</label>
              <input
                id="whatsapp"
                v-model="whatsAppInput"
                class="form-control"
                inputmode="numeric"
                maxlength="20"
                :readonly="whatsAppManaged"
              />
              <!-- Said plainly rather than left to be discovered: editing a field
                   that has no effect reads as a broken save. -->
              <small v-if="whatsAppManaged" class="form-text text-warning">
                {{ t('admin.whatsAppManaged') }}
              </small>
            </div>

            <div class="col-md-4">
              <label class="form-label" for="settings-email">{{ t('admin.email') }}</label>
              <input
                id="settings-email"
                v-model="emailInput"
                type="email"
                class="form-control"
                maxlength="150"
              />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="instagram">{{ t('admin.instagramUrl') }}</label>
              <input id="instagram" v-model="instagramInput" class="form-control" maxlength="255" />
            </div>

            <div class="col-md-6">
              <label class="form-label" for="facebook">{{ t('admin.facebookUrl') }}</label>
              <input id="facebook" v-model="facebookInput" class="form-control" maxlength="255" />
            </div>
          </div>
        </div>

        <!-- COMMERCE -->
        <div class="card mb-3">
          <div class="card-body row g-3">
            <h5 class="mb-0">{{ t('admin.commerce') }}</h5>

            <div class="col-md-3">
              <label class="form-label" for="currency">{{ t('admin.currency') }}</label>
              <input
                id="currency"
                v-model="form.currency"
                class="form-control text-uppercase"
                maxlength="3"
                required
              />
            </div>

            <div class="col-md-3">
              <label class="form-label" for="locale">{{ t('admin.locale') }}</label>
              <!--
                Only the languages this deployment enables (ENABLED_LOCALES in
                the API's .env), each named in itself: "English (New Zealand)"
                is findable by someone who cannot read Portuguese.
              -->
              <select id="locale" v-model="form.locale" class="form-select">
                <option v-for="option in enabledLocales" :key="option" :value="option">
                  {{ localeName(option) }}
                </option>
              </select>
            </div>

            <div class="col-md-3">
              <label class="form-label" for="delivery-fee">{{ t('admin.deliveryFee') }}</label>
              <input
                id="delivery-fee"
                v-model.number="form.deliveryFee"
                type="number"
                step="0.01"
                min="0"
                required
                class="form-control"
              />
            </div>

            <div class="col-md-3">
              <label class="form-label" for="min-delivery">{{ t('admin.minDeliveryTotal') }}</label>
              <input
                id="min-delivery"
                v-model.number="form.minDeliveryTotal"
                type="number"
                step="0.01"
                min="0"
                required
                class="form-control"
              />
            </div>

            <div class="col-md-6">
              <div class="form-check">
                <input
                  id="delivery-enabled"
                  v-model="form.deliveryEnabled"
                  class="form-check-input"
                  type="checkbox"
                />
                <label class="form-check-label" for="delivery-enabled">
                  {{ t('admin.deliveryEnabled') }}
                </label>
              </div>

              <div class="form-check">
                <input
                  id="pickup-enabled"
                  v-model="form.pickupEnabled"
                  class="form-check-input"
                  type="checkbox"
                />
                <label class="form-check-label" for="pickup-enabled">
                  {{ t('admin.pickupEnabled') }}
                </label>
              </div>
            </div>

            <div class="col-md-6">
              <label class="form-label" for="delivery-cities">
                {{ t('admin.deliveryCities') }}
              </label>
              <textarea
                id="delivery-cities"
                v-model="citiesText"
                class="form-control"
                rows="3"
              ></textarea>
            </div>
          </div>
        </div>

        <!-- CHECKOUT -->
        <div class="card mb-3">
          <div class="card-body">
            <h5 class="mb-3">{{ t('admin.checkoutFields') }}</h5>

            <div class="form-check">
              <input
                id="collect-tax-id"
                v-model="form.collectTaxId"
                class="form-check-input"
                type="checkbox"
              />
              <label class="form-check-label" for="collect-tax-id">
                {{ t('admin.collectTaxId') }}
              </label>
            </div>

            <div class="form-check">
              <input
                id="collect-postal"
                v-model="form.collectPostalCode"
                class="form-check-input"
                type="checkbox"
              />
              <label class="form-check-label" for="collect-postal">
                {{ t('admin.collectPostalCode') }}
              </label>
            </div>
          </div>
        </div>

        <!-- OPERATION -->
        <div class="card mb-3">
          <div class="card-body">
            <h5 class="mb-3">{{ t('admin.openingHours') }}</h5>

            <div v-for="weekday in weekdays" :key="weekday" class="row g-2 align-items-center mb-2">
              <div class="col-md-2">
                <strong class="small">{{ t(`weekday.${weekday}`) }}</strong>
              </div>

              <div class="col-md-10">
                <div
                  v-for="(range, index) in rangesFor(weekday)"
                  :key="index"
                  class="d-flex align-items-center gap-2 mb-1"
                >
                  <input
                    v-model="range.open"
                    type="time"
                    class="form-control form-control-sm"
                    style="max-width: 8rem"
                    :aria-label="t('admin.opensAt', { day: t('weekday.' + weekday) })"
                  />
                  <span>–</span>
                  <input
                    v-model="range.close"
                    type="time"
                    class="form-control form-control-sm"
                    style="max-width: 8rem"
                    :aria-label="t('admin.closesAt', { day: t('weekday.' + weekday) })"
                  />
                  <button
                    type="button"
                    class="btn btn-sm btn-outline-danger"
                    @click="removeRange(weekday, index)"
                  >
                    {{ t('common.remove') }}
                  </button>
                </div>

                <button
                  type="button"
                  class="btn btn-sm btn-outline-secondary"
                  @click="addRange(weekday)"
                >
                  {{ t('admin.addRange') }}
                </button>
              </div>
            </div>

            <!--
              COMPLIANCE

              What a customer looks for before sending money to a pharmacy they
              have not used, and what the footer carried none of. Each line shows
              only when filled in, so a shop mid-setup renders nothing rather
              than an empty label.
            -->
            <div class="row g-3 mt-1">
              <div class="col-md-4">
                <label class="form-label" for="business-number">
                  {{ t('admin.businessNumber') }}
                </label>
                <input
                  id="business-number"
                  v-model="businessNumberInput"
                  class="form-control"
                  maxlength="40"
                />
              </div>

              <div class="col-md-4">
                <label class="form-label" for="technical-manager">
                  {{ t('admin.technicalManagerName') }}
                </label>
                <input
                  id="technical-manager"
                  v-model="technicalManagerNameInput"
                  class="form-control"
                  maxlength="120"
                />
              </div>

              <div class="col-md-4">
                <label class="form-label" for="technical-manager-license">
                  {{ t('admin.technicalManagerLicense') }}
                </label>
                <input
                  id="technical-manager-license"
                  v-model="technicalManagerLicenseInput"
                  class="form-control"
                  maxlength="60"
                />
              </div>
            </div>

            <div class="mt-3">
              <label class="form-label" for="footer-text">{{ t('admin.footerText') }}</label>
              <input id="footer-text" v-model="footerInput" class="form-control" maxlength="300" />
            </div>
          </div>
        </div>

        <!-- Not while a picture is on its way: saved now, the form would leave
             out the address the upload is about to write into it. -->
        <button class="btn btn-primary" type="submit" :disabled="saving || heroUploading">
          {{ saving ? t('common.saving') : t('common.save') }}
        </button>
      </form>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useSettingsStore } from '@/stores/settings'
import { enabledLocales, localeName } from '@/i18n'
import { apiError } from '@/services/api'
import { uploadImage } from '@/services/mediaService'
import type { OpeningRange, StoreSettings } from '@/types/storeSettings'
import { MAX_IMAGE_BYTES, megabytes } from '@/utils/imageUpload'

const { t, te, locale } = useI18n()
const settings = useSettingsStore()

const weekdays = [1, 2, 3, 4, 5, 6, 7]

const form = reactive<StoreSettings>(clone(settings.settings))

/** Whether Store:WhatsAppNumber in the environment is overriding the stored row. */
const whatsAppManaged = computed(() => settings.settings.whatsAppNumberIsManagedByEnvironment)

const saving = ref(false)
const saved = ref(false)
const error = ref<string | null>(null)

/**
 * Text inputs bind through these rather than to the nullable fields directly.
 *
 * An empty text input yields `''`, and sending `''` where the API expects null
 * would store empty strings that then render as blank lines on the storefront.
 */
const taglineInput = nullable('tagline')
const logoInput = nullable('logoUrl')
const heroImageInput = nullable('heroImageUrl')
const addressInput = nullable('address')
const cityInput = nullable('city')
const mapInput = nullable('mapQuery')
const phoneInput = nullable('phone')
const whatsAppInput = nullable('whatsAppNumber')
const emailInput = nullable('email')
const instagramInput = nullable('instagramUrl')
const facebookInput = nullable('facebookUrl')
const businessNumberInput = nullable('businessNumber')
const technicalManagerNameInput = nullable('technicalManagerName')
const technicalManagerLicenseInput = nullable('technicalManagerLicense')
const footerInput = nullable('footerText')

function nullable(key: keyof StoreSettings) {
  return computed({
    get: () => (form[key] as string | null) ?? '',
    set: (value: string) => {
      // @ts-expect-error — every key passed here is a `string | null` field.
      form[key] = value.trim() === '' ? null : value
    },
  })
}

/** One city per line reads better in a textarea than a comma-separated string. */
const citiesText = computed({
  get: () => form.deliveryCities.join('\n'),
  set: (value: string) => {
    form.deliveryCities = value
      .split('\n')
      .map((c) => c.trim())
      .filter((c) => c.length > 0)
  },
})

onMounted(async () => {
  if (!settings.loaded) await settings.load()
  Object.assign(form, clone(settings.settings))
  previewHeroImage()
})

// The store is also what the rest of the app renders from, so a reload elsewhere
// should refresh this form as long as it has not been edited yet.
watch(
  () => settings.settings,
  (value) => {
    if (saving.value || saved.value) return

    Object.assign(form, clone(value))
    previewHeroImage()
  },
)

/* ======================
   HERO PICTURE
====================== */
const heroFileInput = ref<HTMLInputElement | null>(null)
// A fresh input after every choice, so choosing the same file again - after a
// failed upload, say - is still a change.
const heroFileKey = ref(0)
const heroUploading = ref(false)
const heroUploaded = ref(false)
const heroUploadError = ref<string | null>(null)

/**
 * What the preview shows: the saved picture, then each one uploaded, or typed
 * and left. Not every keystroke - each half-typed address would be a request
 * for a file that does not exist.
 */
const heroPreviewUrl = ref<string | null>(null)
// The address that failed, as in HeroBanner: a new one gets its own chance.
const heroPreviewBroken = ref<string | null>(null)

const heroPreview = computed(() => {
  const url = heroPreviewUrl.value?.trim()

  return url && url !== heroPreviewBroken.value ? url : null
})

function previewHeroImage() {
  heroPreviewUrl.value = form.heroImageUrl
}

async function uploadHeroImage(event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  heroFileKey.value++
  if (!file) return

  heroUploaded.value = false

  if (file.size > MAX_IMAGE_BYTES) {
    // Refused before a byte is sent; the field keeps whatever it held.
    heroUploadError.value = t('admin.imageTooLarge', {
      size: megabytes(file.size, locale.value),
      max: megabytes(MAX_IMAGE_BYTES, locale.value),
    })
    return
  }

  heroUploadError.value = null
  heroUploading.value = true

  try {
    const asset = await uploadImage(file)

    heroImageInput.value = asset.url
    previewHeroImage()
    heroUploaded.value = true
  } catch (err) {
    // The API's own sentence - the size limit, a file that is not a picture -
    // in the page's language, under the field it is about.
    heroUploadError.value = apiError(err)?.message ?? t('errors.uploadImage')
  } finally {
    heroUploading.value = false
  }
}

function rangesFor(weekday: number): OpeningRange[] {
  form.openingHours[String(weekday)] ??= []
  return form.openingHours[String(weekday)]!
}

function addRange(weekday: number) {
  rangesFor(weekday).push({ open: '08:00', close: '18:00' })
}

function removeRange(weekday: number, index: number) {
  rangesFor(weekday).splice(index, 1)
}

async function save() {
  saving.value = true
  saved.value = false
  error.value = null

  try {
    // Days with no ranges are dropped rather than stored as empty arrays: absent
    // and "closed all day" mean the same thing, and one representation is enough.
    const payload = clone(form)

    payload.openingHours = Object.fromEntries(
      Object.entries(payload.openingHours).filter(([, ranges]) => ranges.length > 0),
    )

    await settings.save(payload)
    saved.value = true
  } catch (err) {
    error.value = messageFor(err)
  } finally {
    saving.value = false
  }
}

/**
 * The API's own reason, in the page's language, after the label of the field
 * it is about: "Nome da loja: Use no máximo 100 caracteres." The API's
 * validation messages leave the field out - .NET would name it in English
 * PascalCase - and key it instead: StoreName, OpeningHours[1][0].Open.
 */
function messageFor(err: unknown): string {
  const error = apiError(err)
  if (!error) return t('admin.saveFailed')

  const field = error.field?.replace(/^\$\./, '').split(/[.[]/)[0] ?? ''
  const key = `admin.${field.charAt(0).toLowerCase()}${field.slice(1)}`

  return field && te(key) ? `${t(key)}: ${error.message}` : error.message
}

function clone(value: StoreSettings): StoreSettings {
  return JSON.parse(JSON.stringify(value)) as StoreSettings
}
</script>

<style scoped>
/*
 * The hero's own space (HeroBanner.vue) - 20:9, the whole picture inside - at
 * a size that fits beside the button: what the admin sees is what the shop
 * shows.
 */
.hero-preview {
  width: 10rem;
  height: auto;
  aspect-ratio: 20 / 9;
  object-fit: contain;
  border-radius: 0.5rem;
}
</style>
