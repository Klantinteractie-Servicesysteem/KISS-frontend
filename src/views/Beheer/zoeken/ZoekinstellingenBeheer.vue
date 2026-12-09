<template>
  <utrecht-heading :level="1">Zoekinstellingen</utrecht-heading>

  <template v-if="loading">
    <SimpleSpinner />
  </template>

  <template v-else-if="precision !== undefined">
    <beheer-form @submit="submit">
      <template #formFields>
        <label for="precision" class="utrecht-form-label">
          <span>Zoekprecisie ({{ MIN_PRECISION }} - {{ MAX_PRECISION }})</span>
          <input
            class="utrecht-textbox utrecht-textbox--html-input"
            type="number"
            id="precision"
            v-model.number="precision"
            :min="MIN_PRECISION"
            :max="MAX_PRECISION"
            step="1"
            required
          />
        </label>
        <p>
          Bepaalt hoe strikt er wordt gezocht. Een lagere waarde geeft meer
          resultaten (ook minder relevante, en woorden mogen in verschillende
          velden voorkomen). Een hogere waarde geeft minder, maar preciezere
          resultaten. Vanaf {{ STRICT_FROM_PRECISION }} worden typefouten niet
          meer opgevangen. De standaardwaarde is {{ DEFAULT_PRECISION }}.
        </p>
      </template>
      <template #formMenuListItems>
        <li>
          <utrecht-button appearance="primary-action-button" type="submit">
            Opslaan
          </utrecht-button>
        </li>
      </template>
    </beheer-form>
  </template>
</template>

<script setup lang="ts">
import { onMounted, ref } from "vue";
import {
  Heading as UtrechtHeading,
  Button as UtrechtButton,
} from "@utrecht/component-library-vue";
import SimpleSpinner from "@/components/SimpleSpinner.vue";
import beheerForm from "@/components/beheer/BeheerForm.vue";
import { toast } from "@/stores/toast";
import { fetchLoggedIn } from "@/services";

const MIN_PRECISION = 1;
const MAX_PRECISION = 11;
const DEFAULT_PRECISION = 7;
const STRICT_FROM_PRECISION = 8;

const loading = ref(false);
const precision = ref<number>();

const showError = (message?: string) => {
  toast({
    text: message ?? "Er is een fout opgetreden. Probeer het later opnieuw.",
    type: "error",
  });
};

const submit = async () => {
  if (
    !Number.isInteger(precision.value) ||
    precision.value! < MIN_PRECISION ||
    precision.value! > MAX_PRECISION
  ) {
    showError(
      `Vul een geheel getal in tussen ${MIN_PRECISION} en ${MAX_PRECISION}.`,
    );
    return;
  }

  loading.value = true;
  try {
    const response = await fetchLoggedIn("/api/zoekinstellingen", {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ precision: precision.value }),
    });
    if (!response.ok) {
      showError();
      return;
    }
    toast({ text: "opgeslagen" });
  } catch {
    showError();
  } finally {
    loading.value = false;
  }
};

onMounted(async () => {
  loading.value = true;
  try {
    const response = await fetchLoggedIn("/api/zoekinstellingen");
    if (!response.ok) {
      showError();
      return;
    }
    precision.value = (await response.json()).precision;
  } catch {
    showError();
  } finally {
    loading.value = false;
  }
});
</script>
