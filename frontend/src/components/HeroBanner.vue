<template>
  <header class="hero" :class="{ 'has-logo': hasLogo }">
    <div class="container px-4 px-lg-5">
      <div class="hero-layout">
        <!--
          THE LOGO, at the head of this band and above its title, as large as
          the shop's artwork reads best: 90% of a phone's width, up to 800px on
          a wide screen, as tall as the first screen allows (see the styles). In
          the bar beside the name it was held to 32px high, too small to read.

          No alt text: the shop's name is the link in the bar right above, as
          text, and a screen reader saying it twice tells nobody anything.
        -->
        <img v-if="hasLogo" class="hero-logo" :src="settings.settings.logoUrl!" alt="" />

        <!-- THE BRAND: the shop's name in full, from 768px (THE FIRST SCREEN),
             unless the shop's logo, at the head of this band, already shows it. -->
        <p class="hero-brand">{{ brand }}</p>

        <h1 class="hero-title">{{ t('home.heroTitle') }}</h1>

        <!--
          Beside the words, never above them - see THE FIRST SCREEN below. No alt
          text: the shop's name is right next to it, and a screen reader saying
          it twice tells nobody anything. The shop's own photo stays decorative
          too: the admin has nowhere to describe it, and a stock "photo of the
          shop" would tell a screen reader nothing either.

          Hidden, in its own box, until the settings have answered: showing the
          placeholder meanwhile would flash it before the shop's real picture on
          every cold load. `loaded` turns true on a failed load as well, and the
          placeholder is the right picture then.

          Not there at all when the shop has a logo: the logo heads this band
          instead, large, and a small picture of the brand beside a large one
          only repeated it.
        -->
        <img
          v-if="!hasLogo"
          class="hero-image"
          :class="{ 'is-waiting': !settings.loaded }"
          :src="picture"
          alt=""
          width="440"
          height="198"
          decoding="async"
          @error="onPictureError"
        />

        <p class="hero-sub">{{ subtitle }}</p>

        <!-- WHAT THE SHOP PROMISES -->
        <ul v-if="promises.length > 0" class="hero-promises" :aria-label="t('home.promisesLabel')">
          <li v-for="promise in promises" :key="promise">{{ promise }}</li>
        </ul>
      </div>
    </div>
  </header>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useSettingsStore } from '@/stores/settings'
import { formatMoney } from '@/utils/format'

/**
 * What shows until the shop sets its own picture (heroImageUrl, on the admin's
 * settings screen), and whenever that picture fails to load. Imported, so the
 * build inlines it: it costs no request and cannot itself go missing.
 */
import placeholder from '@/assets/hero-placeholder.svg'

/**
 * THE FIRST SCREEN
 *
 * This once was the shop's logo on a dark band and nothing else — 173px of a
 * phone's 844, carrying no words, above a six-field filter form. Measured on
 * the running stack, the first product card began at 571px: more than two
 * thirds of the fold spent before anything was for sale. Text replaced it,
 * because text answers the question a visitor arrives with.
 *
 * The brand came back without undoing that. The picture sits beside the title
 * instead of above it, where it costs no height at all. The name's own line
 * shows from 768px only: on a phone that one line, measured on an iPhone 14,
 * left less than half of the first offer on the screen - and half is what
 * ProductGrid waits for before it counts the offer as seen, so the views on
 * the insights screen dropped as well. The bar above names the shop there.
 * The E2E suite holds the line: half of the first offer on the first screen.
 *
 * Every promise below is read from store_settings, so a shop that does not
 * deliver never claims to. Nothing here is hardcoded about this pharmacy.
 */
const { t } = useI18n()
const settings = useSettingsStore()

// Empty until the settings arrive (the defaults have no name), and where the
// line shows it keeps its height meanwhile, so the title does not jump.
const brand = computed(() => settings.settings.storeName.trim())

const subtitle = computed(() => settings.settings.tagline?.trim() || t('home.heroSubtitle'))

// A shop with a logo has it head this band, large, in place of the picture
// beside the title and of the line for the name, which it shows already.
const hasLogo = computed(() => Boolean(settings.settings.logoUrl?.trim()))

// The address that failed, rather than a flag: a new address gets its own
// chance without anything having to reset this.
const broken = ref<string | null>(null)

const picture = computed(() => {
  const url = settings.settings.heroImageUrl?.trim()

  return url && url !== broken.value ? url : placeholder
})

/** A moved or mistyped picture falls back to the placeholder, not a torn icon. */
function onPictureError() {
  if (picture.value !== placeholder) broken.value = picture.value
}

const promises = computed<string[]>(() => {
  // Nothing until the shop's own settings have actually arrived.
  //
  // main.ts starts settings.load() without awaiting it, so the first render
  // runs against DEFAULT_SETTINGS - and those carry deliveryEnabled: true with
  // deliveryFee: 0, while the backend's own default fee is 8. Reading them
  // would print "Entrega grátis" above the fold for a shop that charges, on
  // every cold load. The error case is worse: load() swallows its failure and
  // leaves the defaults in place, so the false claim would never correct
  // itself. An empty hero for a moment is the honest version.
  if (!settings.loaded || settings.error) return []

  const s = settings.settings
  const out: string[] = []

  if (s.pickupEnabled) out.push(t('home.promisePickup'))

  if (s.deliveryEnabled) {
    const cities = settings.deliveryCities

    // One city is worth naming; a list is not, and "entrega em 6 cidades" is
    // the honest summary rather than a truncated list ending in an ellipsis.
    if (cities.length === 1) {
      out.push(t('home.promiseDeliveryCity', { city: cities[0] }))
    } else if (cities.length > 1) {
      out.push(t('home.promiseDeliveryCities', { count: cities.length }))
    } else {
      out.push(t('home.promiseDelivery'))
    }

    if (s.deliveryFee <= 0) {
      out.push(t('home.promiseFreeDelivery'))
    } else if (s.minDeliveryTotal > 0) {
      out.push(t('home.promiseMinOrder', { amount: formatMoney(s.minDeliveryTotal) }))
    }
  }

  return out
})
</script>

<style scoped>
/*
 * A dark wash over the shop's own colour, rather than the colour alone.
 * primaryColor is whatever a shop typed into its settings — it can be pale
 * yellow — and white text on it would be unreadable. The overlay guarantees
 * contrast for any value while still letting the brand through.
 */
.hero {
  background:
    linear-gradient(rgba(0, 0, 0, 0.55), rgba(0, 0, 0, 0.68)), var(--brand-primary, #212529);
  color: #fff;
  padding: 1.15rem 0 1.25rem;
}

/*
 * On a phone: the picture beside the title and the subtitle, the promises the
 * full width under them, and no line for the name - see THE FIRST SCREEN.
 */
.hero-layout {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  grid-template-areas:
    'title image'
    'sub image'
    'promises promises';
  column-gap: 1rem;
  align-items: start;
}

.hero-brand {
  grid-area: brand;
  display: none;
  margin: 0 0 0.2rem;
  /* One line's height even while the name is on its way. */
  min-height: 1.35em;
  font-size: 0.95rem;
  font-weight: 600;
  line-height: 1.35;
  letter-spacing: 0.01em;
  overflow-wrap: anywhere;
}

/*
 * A wide space, and the whole picture in it. It was 4:3 and `cover`, which cut
 * a wide banner down to its middle - and a shop's artwork is usually a banner
 * (FarmaVilmo's is 3.4:1), with the name running to its ends. `contain` shows
 * all of it in its own proportions; what the space has to spare stays the
 * band's colour. The space is fixed, not taken from the picture, so nothing
 * moves when the picture arrives.
 *
 * 2.5 times the old width and 1.5 times its height, so 20:9: 10rem by 4.5rem
 * on a phone, 27.5rem by 12.375rem from 768px (below). Never past about 40% of
 * the screen's width, so the title keeps a column it can be read in.
 */
.hero-image {
  grid-area: image;
  align-self: center;
  width: min(10rem, 40vw);
  height: auto;
  aspect-ratio: 20 / 9;
  object-fit: contain;
  border-radius: 0.75rem;
}

.hero-image.is-waiting {
  visibility: hidden;
}

.hero-title {
  grid-area: title;
  margin: 0;
  font-size: clamp(1.5rem, 5.5vw, 2.25rem);
  font-weight: 700;
  line-height: 1.12;
  text-wrap: balance;
}

.hero-sub {
  grid-area: sub;
  margin: 0.35rem 0 0;
  font-size: clamp(0.92rem, 2.6vw, 1.02rem);
  line-height: 1.4;
  color: rgba(255, 255, 255, 0.88);
  max-width: 44ch;
}

.hero-promises {
  grid-area: promises;
  display: flex;
  flex-wrap: wrap;
  gap: 0.4rem;
  margin: 0.7rem 0 0;
  padding: 0;
  list-style: none;
}

.hero-promises li {
  font-size: 0.82rem;
  line-height: 1;
  padding: 0.4rem 0.7rem;
  border-radius: 50rem;
  background: rgba(255, 255, 255, 0.14);
  border: 1px solid rgba(255, 255, 255, 0.22);
}

/*
 * With the shop's logo: the logo on a row of its own at the head, and no
 * picture beside the words, which have the whole width - one column at every
 * size.
 */
.hero.has-logo .hero-layout {
  grid-template-columns: minmax(0, 1fr);
  grid-template-rows: none;
  grid-template-areas:
    'logo'
    'title'
    'sub'
    'promises';
}

/*
 * 90% of the screen, at most 800px - the bundled artwork's own width, past
 * which it would only blur - and never past this band's own padding, whatever
 * the screen (max-width). contain: the whole logo, in its own proportions,
 * whatever shape a shop's is. Rounded, as the picture it replaces was: the
 * artwork usually carries a background of its own, here a block on the band.
 */
.hero-logo {
  grid-area: logo;
  justify-self: center;
  display: block;
  width: min(90vw, 800px);
  max-width: 100%;
  height: auto;
  object-fit: contain;
  border-radius: 0.5rem;
  margin-bottom: 0.7rem;
}

/*
 * From 768px the width is no longer what runs out: the height is. On a laptop
 * - 1280x720, 1366x768 - the bar, an 800x249 logo, the rest of this band, the
 * filters and the count put the first offer almost entirely below the fold.
 * So the logo may be as tall as the screen leaves once those, and half of the
 * first offer, have their room - about 36rem of it - and up to 800px wide,
 * which a 1920x1080 screen reaches. Never under 6rem: on a screen too short
 * for both, the logo stays legible and the offer is the one that waits.
 *
 * width: auto, so max-width and max-height scale it down together, in its
 * own proportions, instead of squashing it into a fixed box.
 */
@media (min-width: 768px) {
  .hero-logo {
    width: auto;
    max-width: min(800px, 100%);
    max-height: max(6rem, calc(100vh - 36rem));
  }
}

/*
 * On a phone, the shop's logo heads this band, large, and the first offer
 * still has to be half on screen - see THE FIRST SCREEN. As pills the promises took two rows there,
 * 52px; as one line of text, dot-separated, the usual three take one. Still a
 * list, so a screen reader hears each promise; still wrapping when it does
 * not fit, rather than a row that scrolls sideways and hides the ones past
 * the edge from anyone on a keyboard. The pills come back from 768px.
 */
@media (max-width: 767.98px) {
  .hero {
    padding: 0.6rem 0 0.65rem;
  }

  .hero-logo {
    margin-bottom: 0.45rem;
  }

  /*
   * Still flex, so a line breaks between promises: the items come out of the
   * template with no space between them, and as inline text there was nowhere
   * to break at all - a long delivery city pushed the page past the screen's
   * edge. One promise longer than the line wraps inside itself instead.
   *
   * 0.76rem: "Retirada no local · Entrega em casa · Pedido mínimo R$ 30,00",
   * the usual three, then fit the 342px a 390px phone leaves them; at 0.8rem
   * they came to 355 and took a second line.
   */
  .hero-promises {
    gap: 0;
    margin-top: 0.4rem;
    font-size: 0.76rem;
    line-height: 1.45;
    color: rgba(255, 255, 255, 0.88);
  }

  .hero-promises li {
    padding: 0;
    border: 0;
    border-radius: 0;
    background: none;
    font-size: inherit;
    line-height: inherit;
  }

  /* Silent where the alt-text syntax is understood; a plain dot elsewhere. */
  .hero-promises li + li::before {
    content: '·';
    content: '·' / '';
    margin: 0 0.3rem;
  }
}

/*
 * From 768px the name has its line, in full however long, and the picture sits
 * beside all of the text, about as tall as it is. 1fr on the last row: what the
 * picture has to spare goes under the promises, not between the lines.
 */
@media (min-width: 768px) {
  .hero-layout {
    grid-template-rows: auto auto auto 1fr;
    grid-template-areas:
      'brand image'
      'title image'
      'sub image'
      'promises image';
    column-gap: 2rem;
  }

  .hero-brand {
    display: block;
  }

  .hero-image {
    width: min(27.5rem, 42vw);
  }

  /*
   * With the shop's logo at the head: no line for the name either, which the
   * logo shows, and a tighter band - every row here is height the logo cannot
   * have on a laptop's screen (.hero-logo above).
   */
  .hero.has-logo {
    padding: 0.85rem 0 0.95rem;
  }

  .hero.has-logo .hero-brand {
    display: none;
  }
}
</style>
