import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useI18n } from 'vue-i18n'
import { useCartStore } from '@/stores/cart'

/**
 * How many items the cart holds, and that number as a sentence.
 *
 * Badges show a bare number; this is what a screen reader announces. Shared by
 * the navigation bar and the floating cart button, so "1 item" is got right in
 * one place rather than read out as "1 itens" in the other.
 */
export function useCartCount() {
  const { t } = useI18n()
  const { itemsCount } = storeToRefs(useCartStore())

  const countLabel = computed(() =>
    itemsCount.value === 1
      ? t('nav.cartCountOne')
      : t('nav.cartCount', { count: itemsCount.value }),
  )

  return { itemsCount, countLabel }
}
