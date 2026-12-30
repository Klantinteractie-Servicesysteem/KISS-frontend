<template>
  <utrecht-heading :level="1">Zoekinstellingen</utrecht-heading>

  <template v-if="loading">
    <SimpleSpinner />
  </template>

  <template v-else-if="precision !== undefined">
    <beheer-form @submit="submit">
      <template #formFields>
        <utrecht-heading :level="2">Zoekprecisie</utrecht-heading>
        <p>
          Bepaalt hoe strikt er wordt gezocht. Een lagere waarde geeft meer
          resultaten (ook minder relevante, en woorden mogen in verschillende
          velden voorkomen). Een hogere waarde geeft minder, maar preciezere
          resultaten. Vanaf {{ STRICT_FROM_PRECISION }} worden typefouten niet
          meer opgevangen. De standaardwaarde is {{ DEFAULT_PRECISION }}.
        </p>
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

        <template v-if="sources.length">
          <utrecht-heading :level="2">Bronnen</utrecht-heading>
          <p>
            Geef bronnen onderling meer of minder gewicht in de zoekresultaten.
            Een bron met een hoger gewicht komt gemiddeld hoger in de
            resultaten. Het is geen vaste volgorde: een zeer goede treffer uit
            een bron met een laag gewicht kan nog steeds boven een zwakke
            treffer uit een bron met een hoog gewicht staan. De standaardwaarde
            is {{ DEFAULT_WEIGHT }} (gewicht {{ MIN_WEIGHT }} -
            {{ MAX_WEIGHT }}).
          </p>
          <label
            v-for="source in sources"
            :key="source.index"
            :for="`weight-${source.index}`"
            class="utrecht-form-label"
          >
            <span>{{ source.name }}</span>
            <input
              class="utrecht-textbox utrecht-textbox--html-input"
              type="number"
              :id="`weight-${source.index}`"
              v-model.number="source.weight"
              :min="MIN_WEIGHT"
              :max="MAX_WEIGHT"
              step="0.1"
              required
            />
          </label>
        </template>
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

const MIN_WEIGHT = 0.1;
const MAX_WEIGHT = 10;
const DEFAULT_WEIGHT = 1;

type Source = { index: string; name: string; weight: number };
const sources = ref<Source[]>([]);

const showError = (message?: string) => {
  toast({
    text: message ?? "Er is een fout opgetreden. Probeer het later opnieuw.",
    type: "error",
  });
};

const put = (url: string, body: unknown) =>
  fetchLoggedIn(url, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });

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

  if (
    sources.value.some(
      (s) =>
        !Number.isFinite(s.weight) ||
        s.weight < MIN_WEIGHT ||
        s.weight > MAX_WEIGHT,
    )
  ) {
    showError(
      `Vul bij elke bron een gewicht in tussen ${MIN_WEIGHT} en ${MAX_WEIGHT}.`,
    );
    return;
  }

  loading.value = true;
  try {
    // sequential, so a rejected first request prevents the second from being applied
    const requests = [
      () =>
        put(
          "/api/zoekinstellingen/bronnen",
          sources.value.map(({ index, weight }) => ({ index, weight })),
        ),
      () =>
        put("/api/zoekinstellingen/precisie", { precision: precision.value }),
    ];
    for (const request of requests) {
      const response = await request();
      if (!response.ok) {
        const message = await response.text().catch(() => "");
        showError(message || undefined);
        return;
      }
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
    const [settings, bronnen] = await Promise.all([
      fetchLoggedIn("/api/zoekinstellingen/precisie"),
      fetchLoggedIn("/api/zoekinstellingen/bronnen"),
    ]);
    if (!settings.ok || !bronnen.ok) {
      showError();
      return;
    }
    // parse both before assigning, so a partial load can't show the save form
    const [settingsBody, sourcesBody] = await Promise.all([
      settings.json(),
      bronnen.json(),
    ]);
    precision.value = settingsBody.precision;
    sources.value = sourcesBody;
  } catch {
    showError();
  } finally {
    loading.value = false;
  }
});
</script>
