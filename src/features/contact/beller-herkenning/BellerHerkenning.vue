<template>
  <section v-if="melding" class="beller-herkenning">
    <div v-if="$slots.default" class="titel">
      <slot />
      <span class="meer" aria-hidden="true">⋮</span>
    </div>
    <p role="status">
      <template v-for="(deel, idx) in melding.delen" :key="idx">
        <strong v-if="deel.vet">{{ deel.tekst }}</strong>
        <template v-else>{{ deel.tekst }}</template>
      </template>
    </p>
  </section>
  <slot v-else />
</template>

<script setup lang="ts">
import { computed } from "vue";
import { useContactmomentStore } from "@/stores/contactmoment";
import { getBellerHerkenningMelding } from "./melding";

const contactmomentStore = useContactmomentStore();

const melding = computed(() =>
  getBellerHerkenningMelding(
    contactmomentStore.huidigContactmoment?.bellerHerkenning,
    contactmomentStore.huidigContactmoment?.telefoonnummerFromUrl,
  ),
);
</script>

<style scoped lang="scss">
.beller-herkenning {
  --utrecht-heading-color: var(--color-headings);

  padding: var(--spacing-default);
  background-color: #e5f2e9;
  color: var(--color-headings);
  border-inline-start: 4px solid #76b0a6;
  border-radius: 4px;

  .titel {
    display: flex;
    justify-content: space-between;
    align-items: center;
    gap: var(--spacing-default);
    padding-block-end: var(--spacing-default);
    margin-block-end: var(--spacing-default);
    border-block-end: 1px solid #cbd8d8;

    :deep(h2) {
      margin: 0;
    }
  }

  .meer {
    font-size: 1.5rem;
    font-weight: bold;
    line-height: 1;
  }

  p {
    margin: 0;
    white-space: pre-line;
  }
}
</style>
