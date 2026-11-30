<template>
  <NavBar />

  <!-- Wrapped so the footer stays at the bottom on short pages. -->
  <main class="flex-grow-1">
    <router-view />
  </main>

  <SiteFooter />

  <!--
    The cart and WhatsApp, fixed to the bottom-right corner. The cart had been
    moved into the navigation bar to free the corner over the product grid; it
    is back here by the shop's choice and keeps its place in the bar as well.
    The footer is taller than the two buttons, so the end of every page can
    still scroll clear of them.
  -->
  <FloatingActions />
</template>

<script setup lang="ts">
import FloatingActions from '@/components/FloatingActions.vue'
import NavBar from '@/components/NavBar.vue'
import SiteFooter from '@/components/SiteFooter.vue'
</script>
