<template>
  <section class="py-4">
    <div class="container">
      <!-- HEADER -->
      <div class="d-flex justify-content-between align-items-center mb-4">
        <h3 class="mb-0">{{ t('insights.title') }}</h3>
        <RouterLink class="btn btn-outline-secondary btn-sm" to="/admin">
          {{ t('insights.back') }}
        </RouterLink>
      </div>

      <!-- RANGE -->
      <div class="card mb-4">
        <div class="card-body row g-2 align-items-end">
          <div class="col-md-3">
            <label class="form-label small" for="insights-from">{{ t('insights.from') }}</label>
            <input id="insights-from" type="date" class="form-control" v-model="range.from" />
          </div>
          <div class="col-md-3">
            <label class="form-label small" for="insights-to">{{ t('insights.to') }}</label>
            <input id="insights-to" type="date" class="form-control" v-model="range.to" />
          </div>
          <div class="col-md-3">
            <button class="btn btn-primary" :disabled="loading" @click="load">
              {{ loading ? t('common.loading') : t('insights.apply') }}
            </button>
          </div>
        </div>
      </div>

      <div v-if="error" class="alert alert-danger">{{ error }}</div>

      <!-- ALERTS -->
      <div v-if="alerts.length > 0" class="card mb-4">
        <div class="card-body">
          <h5 class="mb-3">{{ t('insights.alertsTitle') }}</h5>
          <ul class="mb-0">
            <li v-for="(alert, index) in alerts" :key="index">{{ alert.message }}</li>
          </ul>
        </div>
      </div>

      <!-- FUNNEL -->
      <div class="card mb-4">
        <div class="card-body">
          <h5 class="mb-1">{{ t('insights.funnelTitle') }}</h5>
          <p class="text-muted small">{{ t('insights.funnelIntro') }}</p>
          <!-- Said, not hidden: these are upper bounds, never undercounts. -->
          <p class="text-muted small fst-italic">{{ t('insights.funnelCaveat') }}</p>

          <div class="row text-center g-3">
            <div class="col-6 col-md" v-for="step in funnelSteps" :key="step.label">
              <div class="border rounded py-3 h-100">
                <div class="fs-4 fw-bold">{{ step.value }}</div>
                <div class="small text-muted">{{ step.label }}</div>
                <div v-if="step.rate !== null" class="small text-success">
                  {{ percent(step.rate) }}
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- SALES -->
      <div class="card mb-4">
        <div class="card-body">
          <h5 class="mb-1">{{ t('insights.salesTitle') }}</h5>
          <p class="text-muted small">{{ t('insights.salesIntro') }}</p>

          <div class="row text-center g-3">
            <div class="col-6 col-md-3">
              <div class="border rounded py-3">
                <div class="fs-5 fw-bold">{{ sales.orders }}</div>
                <div class="small text-muted">{{ t('insights.orders') }}</div>
              </div>
            </div>
            <div class="col-6 col-md-3">
              <div class="border rounded py-3">
                <div class="fs-5 fw-bold">{{ money(sales.revenue) }}</div>
                <div class="small text-muted">{{ t('insights.revenue') }}</div>
              </div>
            </div>
            <div class="col-6 col-md-3">
              <div class="border rounded py-3">
                <div class="fs-5 fw-bold">{{ money(sales.averageOrderValue) }}</div>
                <div class="small text-muted">{{ t('insights.averageOrder') }}</div>
              </div>
            </div>
            <div class="col-6 col-md-3">
              <div class="border rounded py-3">
                <div class="fs-5 fw-bold">
                  {{ sales.pickupOrders }} / {{ sales.deliveryOrders }}
                </div>
                <div class="small text-muted">{{ t('insights.pickupDelivery') }}</div>
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- PERFORMANCE -->
      <div class="card mb-4">
        <div class="card-body">
          <h5 class="mb-1">{{ t('insights.performanceTitle') }}</h5>
          <p class="text-muted small">{{ t('insights.performanceIntro') }}</p>

          <div class="table-responsive">
            <table class="table table-sm align-middle">
              <thead>
                <tr>
                  <th>{{ t('insights.columns.promotion') }}</th>
                  <th class="text-end">{{ t('insights.columns.views') }}</th>
                  <th class="text-end">{{ t('insights.columns.addToCart') }}</th>
                  <th class="text-end">{{ t('insights.columns.conversion') }}</th>
                  <th class="text-end">{{ t('insights.columns.quantity') }}</th>
                  <th class="text-end">{{ t('insights.columns.revenue') }}</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="row in performance" :key="row.promotionId">
                  <td>
                    {{ row.name }}
                    <span v-if="row.sourcePromotionId" class="badge bg-light text-dark ms-1">
                      {{ t('insights.reactivated') }}
                    </span>
                  </td>
                  <td class="text-end">{{ row.views }}</td>
                  <td class="text-end">{{ row.addToCart }}</td>
                  <td class="text-end">{{ percent(row.conversionRate) }}</td>
                  <td class="text-end">{{ row.orderedQuantity }}</td>
                  <td class="text-end">{{ money(row.revenue) }}</td>
                </tr>
                <tr v-if="performance.length === 0">
                  <td colspan="6" class="text-center text-muted">{{ t('insights.noData') }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <!-- EXPORT -->
      <div class="card">
        <div class="card-body">
          <h5 class="mb-1">{{ t('insights.exportTitle') }}</h5>
          <p class="text-muted small">{{ t('insights.exportIntro') }}</p>

          <div class="d-flex flex-wrap gap-2">
            <button
              v-for="dataset in datasets"
              :key="dataset"
              class="btn btn-sm btn-outline-primary"
              :disabled="downloading === dataset"
              @click="download(dataset)"
            >
              {{ downloading === dataset ? t('insights.downloading') : datasetName(dataset) }}
            </button>
          </div>
        </div>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { useI18n } from 'vue-i18n'
import {
  defaultRange,
  downloadExport,
  getAlerts,
  getFunnel,
  getPromotionPerformance,
  getSales,
  listExportDatasets,
} from '@/services/insightsService'
import { formatMoney, formatPercent } from '@/utils/format'
import type {
  Funnel,
  OperationalAlert,
  PromotionPerformance,
  SalesSummary,
} from '@/types/analytics'

const { t, te } = useI18n()

const range = ref(defaultRange())

const funnel = ref<Funnel>({
  promotionViews: 0,
  addToCart: 0,
  checkoutStarted: 0,
  whatsAppClicks: 0,
  orders: 0,
  viewToCartRate: 0,
  cartToCheckoutRate: 0,
  checkoutToHandoffRate: 0,
})

const sales = ref<SalesSummary>({
  orders: 0,
  revenue: 0,
  averageOrderValue: 0,
  pickupOrders: 0,
  deliveryOrders: 0,
})

const performance = ref<PromotionPerformance[]>([])
const alerts = ref<OperationalAlert[]>([])
const datasets = ref<string[]>([])

const loading = ref(false)
const downloading = ref<string | null>(null)
const error = ref<string | null>(null)

const funnelSteps = computed(() => [
  { label: t('insights.funnel.views'), value: funnel.value.promotionViews, rate: null },
  {
    label: t('insights.funnel.addToCart'),
    value: funnel.value.addToCart,
    rate: funnel.value.viewToCartRate,
  },
  {
    label: t('insights.funnel.checkout'),
    value: funnel.value.checkoutStarted,
    rate: funnel.value.cartToCheckoutRate,
  },
  {
    label: t('insights.funnel.whatsApp'),
    value: funnel.value.whatsAppClicks,
    rate: funnel.value.checkoutToHandoffRate,
  },
  { label: t('insights.funnel.orders'), value: funnel.value.orders, rate: null },
])

/**
 * The API lists its exports by key ("order-items"). Each known one has a name;
 * one added on the API before this page learns it still shows, as its key.
 */
function datasetName(dataset: string) {
  const key = `insights.datasets.${dataset}`
  return te(key) ? t(key) : dataset
}

// Formatting follows the shop's own locale and currency; the dashboard used to
// hardcode pt-BR and BRL, which reported a New Zealand shop's revenue in reais.
const percent = formatPercent
const money = formatMoney

async function load() {
  loading.value = true
  error.value = null

  try {
    const [funnelData, performanceData, salesData, alertsData] = await Promise.all([
      getFunnel(range.value),
      getPromotionPerformance(range.value),
      getSales(range.value),
      getAlerts(),
    ])

    funnel.value = funnelData
    performance.value = performanceData
    sales.value = salesData
    alerts.value = alertsData
  } catch {
    error.value = t('errors.loadInsights')
  } finally {
    loading.value = false
  }
}

async function download(dataset: string) {
  downloading.value = dataset
  error.value = null

  try {
    await downloadExport(dataset, range.value)
  } catch {
    error.value = t('errors.exportDataset', { dataset: datasetName(dataset) })
  } finally {
    downloading.value = null
  }
}

onMounted(async () => {
  await load()

  try {
    datasets.value = await listExportDatasets()
  } catch {
    datasets.value = []
  }
})
</script>
