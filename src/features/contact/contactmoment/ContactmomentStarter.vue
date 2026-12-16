<template>
  <div v-if="contactmomentStore.loading" class="spinner-container">
    <simple-spinner />
  </div>

  <utrecht-button
    v-else
    class="start-button"
    type="button"
    @click="onStartContactMoment"
    v-bind="$attrs"
  >
    Nieuw
    {{ !contactmomentStore.contactmomenten.length ? "contactmoment" : "" }}
  </utrecht-button>

  <prompt-modal
    :dialog="beforeStopDialog"
    message="Let op, je hebt het contactverzoek niet afgerond. Als je een nieuw contactmoment start, wordt het contactverzoek niet verstuurd."
  />
</template>

<script lang="ts">
export default {
  inheritAttrs: false,
};
</script>

<script setup lang="ts">
import { Button as UtrechtButton } from "@utrecht/component-library-vue";
import { useContactmomentStore } from "@/stores/contactmoment";
import { useAttrs } from "vue";
import { useStartContactmoment } from "./use-start-contactmoment";
import { useConfirmDialog } from "@vueuse/core";
import SimpleSpinner from "@/components/SimpleSpinner.vue";
import PromptModal from "@/components/PromptModal.vue";

const beforeStopDialog = useConfirmDialog();

const attrs = useAttrs();
const contactmomentStore = useContactmomentStore();

const startContactmoment = useStartContactmoment();

const onStartContactMoment = async () => {
  if (attrs.disabled) return;
  await startContactmoment();
};
</script>

<style scoped lang="scss">
.spinner-container {
  color: var(--color-white);
}

.start-button {
  --utrecht-button-min-inline-size: 100%;
  --utrecht-button-background-color: var(--color-accent);
  --utrecht-button-color: var(--color-accent-text);
  --utrecht-button-hover-background-color: var(--color-accent-hover);
  --utrecht-button-hover-color: var(--color-black);
}
</style>
