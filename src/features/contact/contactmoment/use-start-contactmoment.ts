import { nextTick } from "vue";
import { useRouter } from "vue-router";
import { useContactmomentStore } from "@/stores/contactmoment";
import { herkenBeller } from "@/features/contact/beller-herkenning/service";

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

    const contactmoment = contactmomentStore.huidigContactmoment;
    if (contactmoment && options?.telefoonnummer) {
      // not awaited: the contactmoment must be usable while OpenKlant is searched
      contactmoment.bellerHerkenning = { status: "bezig" };
      herkenBeller(options.telefoonnummer).then((result) => {
        contactmoment.bellerHerkenning = result;
      });
    }

    router.push("/personen");

    nextTick(() => {
      document.getElementById("cm-notitieblok")?.focus();
    });
  };
}
