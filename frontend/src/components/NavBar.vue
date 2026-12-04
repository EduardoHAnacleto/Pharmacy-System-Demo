<template>
  <!--
    bg-body-tertiary, not bg-light: the same #f8f9fa by day, but it follows
    night mode, where bg-light stays light.
  -->
  <nav class="navbar navbar-expand-lg bg-body-tertiary">
    <div class="container px-3 px-lg-5">
      <!--
        The name only. The shop's logo is large, inside the offers' band on the
        home page (HeroBanner.vue); a 32px copy here as well put the brand on
        the page twice, the small one too small to read.
      -->
      <RouterLink to="/" class="navbar-brand d-flex align-items-center gap-2 me-2">
        <!-- Cut with an ellipsis when the row is short: on a phone the name
             shares it with the theme and account buttons and the menu toggler. -->
        <span class="navbar-brand-name">{{ settings.settings.storeName }}</span>
      </RouterLink>

      <!--
        Always at the bar's right edge. Outside the collapsing menu, so a phone
        shows it without opening anything; after the links on a desktop
        (order-lg-last). The shopkeeper's way in used to live only in the footer;
        it is here by the shop's choice, and the footer keeps its link too.
      -->
      <div class="navbar-end d-flex align-items-center gap-2 ms-auto order-lg-last">
        <!--
          Day or night, for the whole site. One name and aria-pressed, so a
          screen reader hears "Modo noturno, pressionado" rather than a label
          that changes under it; the icon shows where a tap goes - a moon by
          day, a sun by night - and the tooltip says it in words.
        -->
        <button
          type="button"
          class="btn btn-outline-secondary nav-theme"
          :aria-pressed="theme.isDark"
          :aria-label="t('nav.nightMode')"
          :title="theme.isDark ? t('nav.toDay') : t('nav.toNight')"
          @click="theme.toggle()"
        >
          <i class="bi" :class="theme.isDark ? 'bi-sun' : 'bi-moon-stars'" aria-hidden="true"></i>
        </button>

        <RouterLink :to="account.to" class="btn btn-outline-primary nav-account">
          <i class="bi bi-person-circle" aria-hidden="true"></i>
          <span>{{ account.label }}</span>
        </RouterLink>

        <!--
          Opened and closed by Vue, not by Bootstrap's data-bs-toggle: Bootstrap
          closes the menu only when its own button is tapped, and in a single-page
          app the page changes underneath without a reload. On a phone the menu
          stayed open over every page after the first tap.
        -->
        <button
          class="navbar-toggler"
          type="button"
          aria-controls="navbarSupportedContent"
          :aria-expanded="open"
          :aria-label="t('nav.menu')"
          @click="open = !open"
        >
          <span class="navbar-toggler-icon"></span>
        </button>
      </div>

      <div id="navbarSupportedContent" class="collapse navbar-collapse" :class="{ show: open }">
        <!-- Also on a tap of the current page's own link, which changes no route. -->
        <ul class="navbar-nav nav-boxes me-auto ms-lg-4" @click="open = false">
          <li class="nav-item">
            <RouterLink to="/" class="nav-link" active-class="active">
              <i class="bi bi-house" aria-hidden="true"></i>
              {{ t('nav.home') }}
            </RouterLink>
          </li>
          <li class="nav-item">
            <RouterLink to="/cart" class="nav-link cart-link" active-class="active">
              <i class="bi bi-cart3" aria-hidden="true"></i>
              {{ t('nav.cart') }}
              <span v-if="itemsCount > 0" class="cart-count" :aria-label="countLabel">
                {{ itemsCount }}
              </span>
            </RouterLink>
          </li>
          <li class="nav-item">
            <RouterLink to="/contact" class="nav-link" active-class="active">
              <i class="bi bi-telephone" aria-hidden="true"></i>
              {{ t('nav.contact') }}
            </RouterLink>
          </li>
        </ul>
      </div>
    </div>
  </nav>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { useCartCount } from '@/composables/useCartCount'
import { useAuthStore } from '@/stores/auth'
import { useSettingsStore } from '@/stores/settings'
import { useThemeStore } from '@/stores/theme'

const { t } = useI18n()
const settings = useSettingsStore()
const auth = useAuthStore()
const theme = useThemeStore()

/** Whether the collapsed (phone-width) menu is open. */
const open = ref(false)

// Any navigation closes it - including one from a link in the page itself,
// such as the cart's "Continuar".
const route = useRoute()
watch(
  () => route.fullPath,
  () => (open.value = false),
)

const { itemsCount, countLabel } = useCartCount()

/**
 * "Login" for a visitor; straight to the admin for a shopkeeper already signed
 * in. An admin, not anyone signed in: the admin's routes let only that role in,
 * and any other account was offered "Administração" only to be sent to /login.
 */
const account = computed(() =>
  auth.isAdmin ? { to: '/admin', label: t('nav.admin') } : { to: '/login', label: t('nav.login') },
)
</script>

<style scoped>
/*
 * The name gives way first, so the account button never leaves its corner.
 * Below the desktop breakpoint the bar wraps, and it wrapped the button and
 * the toggler onto a second row rather than shorten the name; a zero basis
 * gives the name only what the row has left, cut with an ellipsis.
 */
.navbar-brand {
  min-width: 0;
}

@media (max-width: 991.98px) {
  .navbar-brand {
    flex: 1 1 0;
  }
}

.navbar-brand-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.navbar-end {
  flex-shrink: 0;
}

/*
 * On the page's own colour, not the bar's. An outline button is transparent,
 * and the shop's colour as text is worked out to read on the page
 * (utils/brandPalette.ts): on the bar's #f8f9fa, Login in the default blue was
 * 4.27:1, under the 4.5 text needs. Hover and pressed keep their own fills.
 */
.nav-account,
.nav-theme {
  --bs-btn-bg: var(--bs-body-bg);
}

.nav-account {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  min-height: 44px;
}

/* A square of the same height as the account button beside it. */
.nav-theme {
  display: inline-grid;
  place-items: center;
  width: 44px;
  height: 44px;
  padding: 0;
  font-size: 1.15rem;
}

/*
 * Each link a box of its own: separated, with a 44 px target - the size a
 * thumb can hit without catching its neighbour - and the current page filled
 * with the shop's colour, so it reads as "you are here" at a glance.
 */
.nav-boxes {
  gap: 0.5rem;
  padding-top: 0.75rem;
}

.nav-boxes .nav-link {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  min-height: 44px;
  padding: 0.5rem 1rem;
  border: 1px solid var(--bs-border-color, #dee2e6);
  border-radius: 0.5rem;
  background: var(--bs-body-bg, #fff);
  color: var(--bs-body-color, #212529);
}

.nav-boxes .nav-link:hover,
.nav-boxes .nav-link:focus-visible {
  border-color: var(--brand-primary, #0d6efd);
  color: var(--brand-primary-text, #0d6efd);
}

/* Black or white on the shop's colour, whichever reads (utils/brandPalette.ts). */
.nav-boxes .nav-link.active {
  background: var(--brand-primary, #0d6efd);
  border-color: var(--brand-primary, #0d6efd);
  color: var(--brand-primary-on, #fff);
}

@media (min-width: 992px) {
  .nav-boxes {
    padding-top: 0;
  }
}

/*
 * Not the hardcoded red the old floating badge used: a count is information,
 * not an alarm, and red on a shop that has chosen its own palette was the one
 * colour nobody picked.
 */
.cart-count {
  display: inline-grid;
  place-items: center;
  min-width: 1.35rem;
  height: 1.35rem;
  padding: 0 0.35rem;
  border-radius: 50rem;
  background: var(--brand-primary, #0d6efd);
  color: var(--brand-primary-on, #fff);
  font-size: 0.75rem;
  font-weight: 700;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}

/* Inverted inside the filled box of the current page, or it would vanish. */
.nav-boxes .nav-link.active .cart-count {
  background: var(--brand-primary-on, #fff);
  color: var(--brand-primary, #0d6efd);
}
</style>
