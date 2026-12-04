<template>
  <HeroBanner />

  <PromotionFilters ref="filters" @change="onFilterChange" />

  <!-- HOW MANY -->
  <!--
    The grid was an infinite list with no idea how long it was. A count answers
    "is it worth scrolling" before the scrolling, and after a filter it is the
    fastest way to see that something was excluded.
  -->
  <!-- pt-1 on a phone: the first offer's half of the first screen (HeroBanner). -->
  <div v-if="totalItems > 0" class="container px-4 px-lg-5 pt-1 pt-md-2">
    <p class="results-count m-0">
      {{ countLabel }}
      <span v-if="endingSoonLabel" class="results-count__urgent">· {{ endingSoonLabel }}</span>
    </p>
  </div>

  <!-- LIST STATE: what fills the space when there is no grid -->
  <div v-if="listState === 'loading'" class="text-center py-5" data-state="loading">
    {{ t('home.loading') }}
  </div>

  <div
    v-else-if="listState === 'error'"
    class="list-state container text-center py-5"
    role="alert"
    data-state="error"
  >
    <p class="fw-semibold fs-5 mb-1">{{ t('home.errorTitle') }}</p>
    <p class="text-muted mb-3">{{ t('home.errorHint') }}</p>
    <button type="button" class="btn btn-outline-dark btn-sm" @click="retry">
      {{ t('home.retry') }}
    </button>
  </div>

  <div
    v-else-if="listState === 'noResults'"
    class="text-center text-muted py-5"
    data-state="noResults"
  >
    {{ t('filters.noResults') }}
  </div>

  <div
    v-else-if="listState === 'empty'"
    class="list-state container text-center py-5"
    data-state="empty"
  >
    <p class="fw-semibold fs-5 mb-1">{{ t('home.emptyTitle') }}</p>
    <p class="text-muted m-0">{{ t('home.emptyHint') }}</p>
  </div>

  <!-- GRID -->
  <ProductGrid v-if="promotions.length > 0" :products="promotions" />

  <!-- LOADING MORE -->
  <div v-if="loading && promotions.length > 0 && hasMore" class="text-center py-3">
    {{ t('home.loadingMore') }}
  </div>

  <!--
    A later page failed. The grid stays: the visitor keeps what already loaded,
    and the sentinel will not fire again on its own — it is already on screen,
    so no new intersection happens — which is why this needs a button.
  -->
  <div
    v-else-if="error && promotions.length > 0"
    class="text-center py-3"
    role="alert"
    data-state="loadMoreFailed"
  >
    <span class="text-muted">{{ t('home.loadMoreFailed') }}</span>
    <button type="button" class="btn btn-link btn-sm" @click="retry">
      {{ t('home.retry') }}
    </button>
  </div>

  <!-- SENTINEL -->
  <div ref="sentinel" style="height: 1px"></div>
</template>

<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref, useTemplateRef } from 'vue'
import { useI18n } from 'vue-i18n'
import { useSettingsStore } from '@/stores/settings'

import HeroBanner from '@/components/HeroBanner.vue'
import ProductGrid from '@/components/ProductGrid.vue'
import PromotionFilters from '@/components/PromotionFilters.vue'
import { useInfinitePromotions } from '@/hooks/useInfinitePromotions'
import { endingSoonIn } from '@/utils/promotionUrgency'
import type { PromotionFilter } from '@/services/itemPromotionService'

const { t } = useI18n()
const { promotions, loading, hasMore, error, totalItems, loadMore, applyFilter } =
  useInfinitePromotions()

const settings = useSettingsStore()
const filters = useTemplateRef('filters')

/**
 * Tries again — the failed page, and whatever failed alongside it.
 *
 * loadMore() and not reload(): a failed request never advanced the page number,
 * so loadMore asks for exactly the page that failed — page one when the grid is
 * empty, page N when it is not — and keeps whatever is already on screen.
 *
 * The shop's settings and the category list are fetched once, at page load, in
 * the same instant as the first page, so an outage that fails the grid fails
 * them too, and neither ever asks again on its own. Retrying only the grid
 * brought the offers back under a header reading the default "Loja", with no
 * delivery promises, no category chips and no CNPJ in the footer, until the
 * visitor reloaded. Both calls below are no-ops when their own data arrived.
 */
function retry() {
  void loadMore()

  if (settings.error) void settings.load()
  void filters.value?.retryCategories()
}

const countLabel = computed(() =>
  totalItems.value === 1 ? t('home.countOne') : t('home.count', { count: totalItems.value }),
)

/**
 * How many of the matching promotions are in their final week.
 *
 * Only once every page is loaded. The grid can count what it holds, and until
 * the last page arrives that is a subset — the number would start low and climb
 * as the visitor scrolled, which is worse than not showing it.
 */
const endingSoonLabel = computed(() => {
  if (hasMore.value || loading.value) return null

  const now = new Date()
  const count = promotions.value.filter((p) => endingSoonIn(p.dateEnd, now) !== null).length

  if (count === 0) return null

  return count === 1 ? t('home.countEndingSoonOne') : t('home.countEndingSoon', { count })
})

const sentinel = ref<HTMLElement | null>(null)

// Distinguishes "no promotions at all" from "nothing matched" — the same empty
// grid otherwise leaves a visitor unsure whether to clear their filter.
const filtered = ref(false)

/**
 * What fills the space where the grid would be, when there is no grid.
 *
 *   'loading'    the first page of the current set is on its way
 *   'error'      the first page failed — offer a retry
 *   'noResults'  the API answered, nothing matched the visitor's filter
 *   'empty'      the API answered, and the shop has no live offers at all
 *   null         there are promotions on screen: show the grid
 *
 * A later page failing is not one of these: the grid stays, and the template
 * shows its own retry line under it.
 */
type ListState = 'loading' | 'error' | 'noResults' | 'empty' | null

const listState = computed<ListState>(() => {
  // Anything on screen wins. A later page failing has its own line under the
  // grid; replacing what the visitor already has with an error would be worse.
  if (promotions.value.length > 0) return null

  // Before the "has anything answered" test below: a failed request leaves
  // hasMore untouched, so a failure would otherwise read as loading forever,
  // with no retry. It also beats noResults — a filtered request that failed
  // matched nothing only because it never ran, and "clear your filter" would
  // send the visitor the wrong way.
  if (error.value) return 'error'

  // hasMore starts true and only a response can turn it false, so true with
  // nothing on screen means no answer has arrived for this set yet. That
  // includes the very first render, which happens before onMounted has asked
  // for anything — `loading` is still false there, and testing it instead
  // would flash "no offers" at every visitor on every page load.
  if (hasMore.value) return 'loading'

  return filtered.value ? 'noResults' : 'empty'
})

let observer: IntersectionObserver | null = null

async function onFilterChange(filter: PromotionFilter) {
  filtered.value = Boolean(
    filter.search?.trim() ||
    filter.categoryId ||
    typeof filter.minPrice === 'number' ||
    typeof filter.maxPrice === 'number',
  )

  await applyFilter(filter)
}

// No realtime channel. Each open tab used to hold a SignalR WebSocket to the
// API so the grid could reload itself when a promotion changed - one permanent
// connection per visitor, straight to the origin, which is exactly the load the
// Cloudflare edge cache exists to keep off it. The edge holds the list for under
// a minute, so a visitor who opens or reloads the page sees the change; one who
// has it open sees it on their next visit. See docs/adr/0009.
onMounted(() => {
  observer = new IntersectionObserver(
    (entries) => {
      const [entry] = entries
      if (!entry) return
      if (entry.isIntersecting && hasMore.value) {
        loadMore()
      }
    },
    {
      root: null,
      rootMargin: '200px',
      threshold: 0,
    },
  )

  if (sentinel.value) {
    observer.observe(sentinel.value)
  }

  loadMore()
})

onBeforeUnmount(() => {
  if (observer && sentinel.value) {
    observer.unobserve(sentinel.value)
  }
})
</script>
