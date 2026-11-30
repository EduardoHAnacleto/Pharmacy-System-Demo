<template>
  <!--
    Fixed to the bottom-right corner, so they stay on screen however far the
    visitor scrolls: the cart above, WhatsApp below, where a thumb rests.
    Not on the admin screens, where they would sit over the shopkeeper's forms
    and offer them their own shop's cart and chat.
  -->
  <div v-if="shown" class="floating-actions">
    <RouterLink v-if="cartShown" to="/cart" class="floating-action cart-float">
      <i class="bi bi-cart3" aria-hidden="true"></i>
      <span v-if="itemsCount > 0" class="floating-count" aria-hidden="true">{{ itemsCount }}</span>
      <!-- Spelled out for a screen reader: the icon and the badge say nothing. -->
      <span class="visually-hidden">
        {{ t('nav.cart') }}<template v-if="itemsCount > 0">, {{ countLabel }}</template>
      </span>
    </RouterLink>

    <a
      v-if="whatsAppHref"
      :href="whatsAppHref"
      target="_blank"
      rel="noopener"
      class="floating-action whatsapp-float"
      :aria-label="t('contact.whatsapp')"
    >
      <i class="bi bi-whatsapp" aria-hidden="true"></i>
    </a>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useCartCount } from '@/composables/useCartCount'
import { useSettingsStore } from '@/stores/settings'

const { t } = useI18n()
const settings = useSettingsStore()
const route = useRoute()

const { itemsCount, countLabel } = useCartCount()

/**
 * No WhatsApp button when the shop has no number.
 *
 * The number used to be hardcoded here - and to a different number than the
 * one the checkout used, so the two contradicted each other. A button that
 * opens an empty chat is worse than no button.
 */
const whatsAppHref = computed(() => {
  const number = settings.whatsAppNumber
  if (!number) return null

  return `https://wa.me/${number}?text=${encodeURIComponent(t('contact.whatsappGreeting'))}`
})

/**
 * The cart's button is left out on the cart itself, where it would only lead
 * back to the page already open and cover its lines and totals. It is still
 * there on the checkout, as the way back to change a quantity.
 */
const cartShown = computed(() => route.name !== 'cart')

/**
 * Nothing before the first page is known, nothing on the admin screens, and no
 * empty corner when neither button applies.
 *
 * Until the router has resolved its first navigation, `route` is its start
 * location - "/", matching nothing - so a full load of /admin, waiting on the
 * session refresh, showed both buttons over the admin, and /cart its own cart
 * button while the page's code downloaded. The admin is known by its routes'
 * meta, not by a path prefix that a differently cased /Admin slipped past.
 */
const shown = computed(
  () =>
    route.matched.length > 0 &&
    !route.matched.some((record) => record.meta.requiresAuth) &&
    (cartShown.value || whatsAppHref.value !== null),
)
</script>

<style scoped>
/*
 * Inset by the iPhone's safe area as well as a margin, so neither button sits
 * under the home indicator or a rounded corner.
 */
.floating-actions {
  position: fixed;
  right: max(1rem, env(safe-area-inset-right));
  bottom: max(1rem, env(safe-area-inset-bottom));
  z-index: 1030;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.75rem;
}

.floating-action {
  position: relative;
  display: grid;
  place-items: center;
  width: 56px;
  height: 56px;
  border-radius: 50%;
  color: #fff;
  font-size: 1.6rem;
  text-decoration: none;
  box-shadow: 0 2px 8px rgba(0, 0, 0, 0.3);
}

/* Black or white on the shop's colour, whichever reads (utils/brandPalette.ts). */
.cart-float {
  background: var(--brand-primary, #0d6efd);
  color: var(--brand-primary-on, #fff);
}

.cart-float:hover,
.cart-float:focus-visible {
  color: var(--brand-primary-on, #fff);
  filter: brightness(0.9);
}

.whatsapp-float {
  background: #25d366;
  font-size: 2rem;
}

.whatsapp-float:hover,
.whatsapp-float:focus-visible {
  color: #fff;
  background: #1ebe5d;
}

/* The count on the button's shoulder, in the shop's colour rather than red. */
.floating-count {
  position: absolute;
  top: -4px;
  right: -4px;
  display: grid;
  place-items: center;
  min-width: 1.4rem;
  height: 1.4rem;
  padding: 0 0.35rem;
  border: 2px solid var(--brand-primary, #0d6efd);
  border-radius: 50rem;
  background: #fff;
  /* White in either mode, so the day text shade: the one that reads on white. */
  color: var(--brand-primary-text-day, #0d6efd);
  font-size: 0.75rem;
  font-weight: 700;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}
</style>
