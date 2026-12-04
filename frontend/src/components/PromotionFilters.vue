<template>
  <section class="filters py-3 border-bottom bg-body-tertiary">
    <div class="container filters-inner px-4 px-lg-5">
      <!-- CATEGORIES -->
      <!--
        A row of chips rather than a <select>. Category is the one filter a
        pharmacy customer actually reaches for, and a dropdown hides every
        option behind a tap that first asks them to guess what is inside.
      -->
      <div
        v-if="categories.length > 0"
        class="chips"
        role="group"
        :aria-label="t('filters.category')"
      >
        <button
          type="button"
          class="chip"
          :class="{ 'chip--on': categoryId === null }"
          :aria-pressed="categoryId === null"
          @click="selectCategory(null)"
        >
          {{ t('filters.allCategories') }}
        </button>
        <button
          v-for="category in categories"
          :key="category.id"
          type="button"
          class="chip"
          :class="{ 'chip--on': categoryId === category.id }"
          :aria-pressed="categoryId === category.id"
          @click="selectCategory(category.id)"
        >
          {{ category.name }}
        </button>
      </div>

      <form class="filter-row" role="search" @submit.prevent="emitFilter">
        <label class="visually-hidden" for="filter-search">{{ t('filters.search') }}</label>
        <input
          id="filter-search"
          v-model="search"
          type="search"
          class="form-control"
          :placeholder="t('filters.searchPlaceholder')"
          maxlength="100"
        />

        <!--
          Price and sort move behind a disclosure. Six controls held 244px of a
          phone's first screen to serve the two that get used; the rest are for
          the visitor who already knows exactly what they want, and they can ask.
        -->
        <details class="more" ref="moreEl">
          <summary class="more-summary">{{ t('filters.more') }}</summary>

          <div class="more-panel">
            <div class="more-field">
              <label class="form-label small mb-1" for="filter-min">
                {{ t('filters.minPrice') }}
              </label>
              <input
                id="filter-min"
                v-model="minPrice"
                type="number"
                min="0"
                step="0.01"
                class="form-control"
              />
            </div>

            <div class="more-field">
              <label class="form-label small mb-1" for="filter-max">
                {{ t('filters.maxPrice') }}
              </label>
              <input
                id="filter-max"
                v-model="maxPrice"
                type="number"
                min="0"
                step="0.01"
                class="form-control"
              />
            </div>

            <div class="more-field">
              <label class="form-label small mb-1" for="filter-sort">
                {{ t('filters.sort') }}
              </label>
              <select id="filter-sort" v-model="sort" class="form-select">
                <option v-for="option in SORT_OPTIONS" :key="option" :value="option">
                  {{ t(`filters.sortOption.${option}`) }}
                </option>
              </select>
            </div>
          </div>
        </details>

        <button
          v-if="isFiltered"
          class="btn btn-outline-secondary"
          type="button"
          @click="clearFilter"
        >
          {{ t('filters.clear') }}
        </button>
      </form>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { getCategories, type Category, type PromotionFilter } from '@/services/itemPromotionService'
import { retryDelay } from '@/utils/retryDelays'

const SORT_OPTIONS = ['endingSoon', 'priceAsc', 'priceDesc', 'newest', 'name'] as const

const { t } = useI18n()

const emit = defineEmits<{ change: [PromotionFilter] }>()

const categories = ref<Category[]>([])

const search = ref('')
const categoryId = ref<number | null>(null)
// String or number, because Vue makes it so: v-model on <input type="number">
// casts what the visitor types to a number, and leaves '' when the box is
// emptied. Typed as string alone, toNumber() below called .trim() on a number
// and threw inside the debounce timer - the price filter never applied.
const minPrice = ref<string | number>('')
const maxPrice = ref<string | number>('')
const sort = ref<(typeof SORT_OPTIONS)[number]>('endingSoon')

const moreEl = ref<HTMLDetailsElement | null>(null)

const isFiltered = computed(
  () =>
    search.value.trim().length > 0 ||
    categoryId.value !== null ||
    minPrice.value !== '' ||
    maxPrice.value !== '' ||
    sort.value !== 'endingSoon',
)

/** Whether the last attempt to fetch the categories failed. */
let categoriesFailed = false

/** Automatic retries spent since the last success, and the one queued. */
let retryAttempt = 0
let retryTimer: ReturnType<typeof setTimeout> | null = null

function cancelRetry() {
  if (retryTimer === null) return

  clearTimeout(retryTimer)
  retryTimer = null
}

async function loadCategories() {
  cancelRetry()

  try {
    categories.value = await getCategories()
    categoriesFailed = false
    retryAttempt = 0
  } catch {
    // Without categories the chip row is simply not rendered, which leaves
    // search and the disclosure working - and the row comes back on its own:
    // when only this request failed, the grid loaded fine and shows no
    // "try again" for the visitor to press.
    categoriesFailed = true

    const delay = retryDelay(retryAttempt)
    if (delay !== null) {
      retryAttempt++
      retryTimer = setTimeout(() => void loadCategories(), delay)
    }
  }
}

onMounted(loadCategories)
onBeforeUnmount(cancelRetry)

/**
 * Fetches the categories again, but only if the last attempt failed.
 *
 * Called by the storefront's "try again". The outage that fails the grid at
 * page load fails this request too — they leave in the same instant — and
 * nothing else would ever ask again: the offers came back under a filter row
 * with no category chips until the visitor reloaded the whole page.
 */
async function retryCategories() {
  if (categoriesFailed) await loadCategories()
}

defineExpose({ retryCategories })

/**
 * Everything applies on its own; there is no Apply button any more.
 *
 * Search and the price boxes are typed into, so they wait for a pause. The chips
 * and the sort dropdown are single deliberate actions, and making those wait
 * reads as the page ignoring the tap.
 *
 * The old form had an Apply button that only ever mattered for the two price
 * boxes — search and the dropdowns already applied themselves — so it spent a
 * slot on the least used control in the row.
 */
let debounce: ReturnType<typeof setTimeout> | null = null

function debounced() {
  if (debounce) clearTimeout(debounce)
  debounce = setTimeout(emitFilter, 400)
}

watch(search, debounced)
watch([minPrice, maxPrice], debounced)
watch([categoryId, sort], () => emitFilter())

function selectCategory(id: number | null) {
  categoryId.value = id
}

function emitFilter() {
  if (debounce) {
    clearTimeout(debounce)
    debounce = null
  }

  emit('change', {
    search: search.value,
    categoryId: categoryId.value,
    minPrice: toNumber(minPrice.value),
    maxPrice: toNumber(maxPrice.value),
    sort: sort.value,
  })
}

function clearFilter() {
  search.value = ''
  categoryId.value = null
  minPrice.value = ''
  maxPrice.value = ''
  sort.value = 'endingSoon'

  // Collapse the disclosure too: leaving it open with nothing in it invites the
  // reader to look for the filter they just cleared.
  if (moreEl.value) moreEl.value.open = false

  emitFilter()
}

/** An empty or unparseable box means "no bound", not zero. */
function toNumber(value: string | number): number | null {
  if (typeof value === 'number') return Number.isFinite(value) ? value : null

  if (value.trim() === '') return null

  const parsed = Number(value)

  return Number.isFinite(parsed) ? parsed : null
}
</script>

<style scoped>
.chips {
  display: flex;
  gap: 0.4rem;
  overflow-x: auto;
  padding-bottom: 0.55rem;
  margin-bottom: 0.6rem;
  /* Room for the focus ring, which a scroll container would otherwise clip. */
  padding-top: 3px;
  scrollbar-width: thin;
}

.chip {
  flex: 0 0 auto;
  font-size: 0.86rem;
  line-height: 1;
  padding: 0.5rem 0.85rem;
  border-radius: 50rem;
  border: 1px solid var(--bs-border-color, #ced4da);
  background: var(--bs-body-bg, #fff);
  color: inherit;
  white-space: nowrap;
  cursor: pointer;
}

.chip:hover {
  border-color: var(--brand-primary, #0d6efd);
}

.chip--on {
  background: var(--brand-primary, #0d6efd);
  border-color: var(--brand-primary, #0d6efd);
  /* Black or white on the shop's colour, whichever reads (utils/brandPalette.ts). */
  color: var(--brand-primary-on, #fff);
  font-weight: 600;
}

/*
 * Tighter on a phone, where the shop's logo in the offers' band (HeroBanner.vue)
 * leaves less of the first screen for the first offer. After .chips on purpose: same
 * specificity, so the later rule is the one that applies. The !important
 * outranks Bootstrap's py-3 utility, which carries its own.
 */
@media (max-width: 767.98px) {
  .filters {
    padding-top: 0.6rem !important;
    padding-bottom: 0.6rem !important;
  }

  .chips {
    padding-bottom: 0.4rem;
    margin-bottom: 0.45rem;
  }
}

.filter-row {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  flex-wrap: wrap;
}

/*
 * From 768px, one row: the category chips on the left, still scrolling
 * sideways, and the search beside them. Stacked, the two took a row each, and
 * with the shop's logo in the offers' band that second row was the difference
 * between the first offer on the first screen and below it.
 */
@media (min-width: 768px) {
  .filters-inner {
    display: flex;
    align-items: center;
    gap: 1rem;
  }

  .filters-inner > .chips {
    flex: 1 1 auto;
    min-width: 0;
    margin-bottom: 0;
  }

  .filters-inner > .filter-row {
    flex: 0 1 24rem;
  }

  /* With no categories to show, the search has the row to itself. */
  .filters-inner > .filter-row:only-child {
    flex: 1 1 auto;
  }
}

.filter-row .form-control[type='search'] {
  flex: 1 1 12rem;
  min-width: 0;
}

.more {
  flex: 0 0 auto;
}

.more-summary {
  cursor: pointer;
  font-size: 0.88rem;
  padding: 0.5rem 0.2rem;
  white-space: nowrap;
  user-select: none;
}

/*
 * The panel is full width and starts a new row, so opening it pushes the grid
 * down instead of squeezing the search box.
 */
.more-panel {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
  gap: 0.6rem;
  width: 100%;
  padding-top: 0.7rem;
}

.more[open] {
  flex: 1 1 100%;
}
</style>
