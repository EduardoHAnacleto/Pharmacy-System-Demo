import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import i18n from '@/i18n'

const service = {
  getFunnel: vi.fn(),
  getPromotionPerformance: vi.fn(),
  getSales: vi.fn(),
  getAlerts: vi.fn(),
  listExportDatasets: vi.fn(),
  downloadExport: vi.fn(),
}

vi.mock('@/services/insightsService', () => ({
  defaultRange: () => ({ from: '2026-11-01', to: '2026-11-27' }),
  getFunnel: (...a: unknown[]) => service.getFunnel(...a),
  getPromotionPerformance: (...a: unknown[]) => service.getPromotionPerformance(...a),
  getSales: (...a: unknown[]) => service.getSales(...a),
  getAlerts: (...a: unknown[]) => service.getAlerts(...a),
  listExportDatasets: (...a: unknown[]) => service.listExportDatasets(...a),
  downloadExport: (...a: unknown[]) => service.downloadExport(...a),
}))

const { default: InsightsView } = await import('@/views/InsightsView.vue')

const Blank = defineComponent({ render: () => h('div') })

async function mountInsights() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/admin', component: Blank }],
  })
  const wrapper = mount(InsightsView, { global: { plugins: [i18n, router] } })
  await flushPromises()
  return wrapper
}

function reports() {
  service.getFunnel.mockResolvedValue({
    promotionViews: 120,
    addToCart: 30,
    checkoutStarted: 12,
    whatsAppClicks: 10,
    orders: 9,
    viewToCartRate: 0.25,
    cartToCheckoutRate: 0.4,
    checkoutToHandoffRate: 0.833,
  })
  service.getPromotionPerformance.mockResolvedValue([
    {
      promotionId: 1,
      name: 'Dipirona',
      status: 'Active',
      sourcePromotionId: 7,
      views: 50,
      addToCart: 10,
      orderedQuantity: 6,
      revenue: 44.94,
      conversionRate: 0.2,
    },
  ])
  service.getSales.mockResolvedValue({
    orders: 9,
    revenue: 180,
    averageOrderValue: 20,
    pickupOrders: 6,
    deliveryOrders: 3,
  })
  service.getAlerts.mockResolvedValue([
    { kind: 'expiring', promotionId: 1, message: '"Dipirona" termina em 30/11.' },
  ])
  service.listExportDatasets.mockResolvedValue(['orders', 'promotions', 'stock-levels'])
}

describe('InsightsView', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    Object.values(service).forEach((fn) => fn.mockReset())
  })

  it('shows the funnel, sales, alerts and per-promotion performance', async () => {
    reports()
    const wrapper = await mountInsights()
    const text = wrapper.text()

    expect(text).toContain('120')
    expect(text).toContain('25,0%')
    expect(text).toContain('6 / 3')
    expect(text).toContain('"Dipirona" termina em 30/11.')
    // A reactivated promotion is marked, so two runs are not mistaken for one.
    expect(text).toContain('reativada')
    // Named in the page's language; one the page does not know yet keeps its key.
    expect(wrapper.findAll('button.btn-outline-primary').map((b) => b.text())).toEqual([
      'Pedidos',
      'Promoções',
      'stock-levels',
    ])
  })

  it('reloads for a new range', async () => {
    reports()
    const wrapper = await mountInsights()

    const [from, to] = wrapper.findAll('input[type="date"]')
    await from!.setValue('2026-10-01')
    await to!.setValue('2026-10-31')
    await wrapper.find('button.btn-primary').trigger('click')
    await flushPromises()

    expect(service.getFunnel).toHaveBeenLastCalledWith({ from: '2026-10-01', to: '2026-10-31' })
  })

  it('says so when the reports cannot be loaded, and keeps going without exports', async () => {
    service.getFunnel.mockRejectedValue(new Error('offline'))
    service.getPromotionPerformance.mockResolvedValue([])
    service.getSales.mockResolvedValue({})
    service.getAlerts.mockResolvedValue([])
    service.listExportDatasets.mockRejectedValue(new Error('offline'))

    const wrapper = await mountInsights()

    expect(wrapper.find('.alert-danger').text()).toBe('Erro ao carregar os insights.')
    expect(wrapper.text()).toContain('Sem dados no período')
  })

  it('downloads an export, and names the one that failed', async () => {
    reports()
    service.downloadExport.mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error('403'))
    const wrapper = await mountInsights()

    await wrapper.findAll('button.btn-outline-primary')[0]!.trigger('click')
    await flushPromises()
    expect(service.downloadExport).toHaveBeenCalledWith('orders', {
      from: '2026-11-01',
      to: '2026-11-27',
    })
    expect(wrapper.find('.alert-danger').exists()).toBe(false)

    await wrapper.findAll('button.btn-outline-primary')[1]!.trigger('click')
    await flushPromises()
    expect(wrapper.find('.alert-danger').text()).toBe('Erro ao exportar Promoções.')
  })

  it('speaks the shop’s language when it is not Portuguese', async () => {
    reports()
    i18n.global.locale.value = 'en-NZ'
    try {
      const wrapper = await mountInsights()
      const text = wrapper.text()

      expect(text).toContain('Funnel')
      expect(text).toContain('Saw an offer')
      expect(text).toContain('reactivated')
      expect(wrapper.findAll('button.btn-outline-primary').map((b) => b.text())).toEqual([
        'Orders',
        'Offers',
        'stock-levels',
      ])
    } finally {
      i18n.global.locale.value = 'pt-BR'
    }
  })
})
