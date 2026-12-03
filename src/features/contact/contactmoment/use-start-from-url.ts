import { onMounted } from "vue";
import { useRoute, useRouter } from "vue-router";
import { useUserStore } from "@/stores/user";
import { useStartContactmoment } from "./use-start-contactmoment";

export const telefoonnummerQueryParam = "telefoonnummer";

/**
 * Reads the telefoonnummer from the query value.
 * The number is not validated here: an invalid number is prefilled,
 * (the contactverzoek form marks the field as invalid.)
 */
export function parseTelefoonnummer(raw: unknown): string | undefined {
  if (typeof raw !== "string") return undefined;
  return raw.trim() || undefined;
}

/**
 * When KISS is opened with ?telefoonnummer=xxx, start a new contactmoment as soon as
 * the user is logged in.
 */
export function useStartContactmomentFromUrl() {
  const route = useRoute();
  const router = useRouter();
  const userStore = useUserStore();
  const startContactmoment = useStartContactmoment();

  onMounted(async () => {
    if (!(telefoonnummerQueryParam in route.query)) return;
    const telefoonnummer = parseTelefoonnummer(
      route.query[telefoonnummerQueryParam],
    );

    await userStore.promise;
    if (!userStore.user.isLoggedIn) return;

    // remove the number from the url (and history), so a refresh doesn't start another contactmoment
    const query = { ...route.query };
    delete query[telefoonnummerQueryParam];
    await router.replace({ path: route.path, query, hash: route.hash });

    await startContactmoment({ telefoonnummer });
  });
}
