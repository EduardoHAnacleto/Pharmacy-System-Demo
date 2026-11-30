<template>
  <ContactInfo />
</template>

<script setup lang="ts">
// The floating WhatsApp button is rendered once, by MainLayout (FloatingActions);
// having one here as well put two buttons on top of each other on this page.
import ContactInfo from '@/components/ContactInfo.vue'
</script>
