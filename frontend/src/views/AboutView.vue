<template>
  <section class="py-5">
    <div class="container px-4 px-lg-5">
      <div class="row justify-content-center">
        <div class="col-lg-8">
          <h2 class="fw-bolder mb-4">{{ t('about.title') }}</h2>

          <!-- ABOUT THE SHOP -->
          <!--
            Who is behind the shop, from its own settings: a customer weighing up
            a pharmacy they have not used looks for exactly this. Each line shows
            only when filled in, as in the footer.
          -->
          <section id="about" aria-labelledby="about-shop">
            <h3 id="about-shop" class="h4 mt-2">{{ t('about.shopTitle') }}</h3>

            <p v-if="shop.storeName" class="lead mb-1">{{ shop.storeName }}</p>
            <p v-if="shop.tagline" class="text-muted">{{ shop.tagline }}</p>
            <p v-if="shop.footerText">{{ shop.footerText }}</p>

            <dl v-if="facts.length > 0" class="row mt-3 mb-0">
              <template v-for="fact in facts" :key="fact.label">
                <dt class="col-sm-4">{{ fact.label }}</dt>
                <dd class="col-sm-8">{{ fact.value }}</dd>
              </template>
            </dl>

            <h4 class="h5 mt-4">{{ t('about.howTitle') }}</h4>
            <ol class="mb-0">
              <li>{{ t('about.steps.choose') }}</li>
              <li>{{ fulfilmentStep }}</li>
              <li>{{ t('about.steps.details') }}</li>
              <li>{{ t('about.steps.send') }}</li>
            </ol>
          </section>

          <hr class="my-5" />

          <!-- PRIVACY -->
          <!--
            Written as a page rather than a paragraph in the README because the
            claim it makes - that no personal data reaches the server - is the
            product's promise to the shop's customers, and it is enforced by a
            test against the mapped schema.
          -->
          <section id="privacy" aria-labelledby="privacy-title">
            <h3 id="privacy-title" class="h4">{{ t('privacy.title') }}</h3>

            <p class="lead">{{ t('privacy.intro') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.browserTitle') }}</h4>
            <p>{{ t('privacy.browserBody') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.serverTitle') }}</h4>
            <p>{{ t('privacy.serverBody') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.analyticsTitle') }}</h4>
            <p>{{ t('privacy.analyticsBody') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.cartTitle') }}</h4>
            <p>{{ t('privacy.cartBody') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.themeTitle') }}</h4>
            <p>{{ t('privacy.themeBody') }}</p>

            <h4 class="h5 mt-4">{{ t('privacy.contactTitle') }}</h4>
            <p>{{ t('privacy.contactBody') }}</p>
          </section>

          <RouterLink to="/contact" class="btn btn-outline-primary">
            {{ t('contact.title') }}
          </RouterLink>
        </div>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useSettingsStore } from '@/stores/settings'

const { t } = useI18n()
const settings = useSettingsStore()

const shop = computed(() => settings.settings)

/** What the shop has filled in about itself, in the order a customer reads it. */
const facts = computed(() => {
  const s = shop.value
  const manager =
    s.technicalManagerName && s.technicalManagerLicense
      ? `${s.technicalManagerName} — ${s.technicalManagerLicense}`
      : s.technicalManagerName

  return [
    { label: t('contact.address'), value: [s.address, s.city].filter(Boolean).join(' · ') },
    { label: t('contact.phone'), value: s.phone },
    { label: t('contact.email'), value: s.email },
    { label: t('about.businessNumber'), value: s.businessNumber },
    { label: t('about.technicalManager'), value: manager },
  ].filter((fact): fact is { label: string; value: string } => Boolean(fact.value))
})

/** Only the ways this shop hands an order over: a pick-up-only shop offers no delivery. */
const fulfilmentStep = computed(() => {
  const { pickupEnabled, deliveryEnabled } = shop.value

  if (pickupEnabled && !deliveryEnabled) return t('about.steps.fulfilPickup')
  if (deliveryEnabled && !pickupEnabled) return t('about.steps.fulfilDelivery')
  return t('about.steps.fulfilBoth')
})
</script>
