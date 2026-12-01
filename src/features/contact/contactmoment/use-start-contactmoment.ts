import { nextTick } from "vue";
import { useRouter } from "vue-router";
import { useContactmomentStore } from "@/stores/contactmoment";

/**
 * Starts a new contactmoment, navigates to the person search (/personen)
 */
export function useStartContactmoment() {
  const router = useRouter();
  const contactmomentStore = useContactmomentStore();

  return async function startContactmoment(options?: {
    telefoonnummer?: string;
  }) {
    if (contactmomentStore.huidigContactmoment) {
      contactmomentStore.huidigContactmoment.route =
        router.currentRoute.value.fullPath;
    }

    await contactmomentStore.start(options);

    router.push("/personen");

    nextTick(() => {
      document.getElementById("cm-notitieblok")?.focus();
    });
  };
}
