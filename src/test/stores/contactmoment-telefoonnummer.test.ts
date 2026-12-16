import { beforeEach, describe, expect, test } from "vitest";
import { createPinia, setActivePinia } from "pinia";
import {
  useContactmomentStore,
  type ContactmomentKlant,
} from "@/stores/contactmoment";

const klant = (telefoonnummers: string[]): ContactmomentKlant => ({
  id: "1",
  internalId: "1",
  achternaam: "Jansen",
  telefoonnummers,
  emailadressen: [],
  hasContactInformation: true,
});

describe("contactmoment store: telefoonnummer uit url", () => {
  let store: ReturnType<typeof useContactmomentStore>;

  beforeEach(async () => {
    setActivePinia(createPinia());
    store = useContactmomentStore();
    // prevents loading the vragensets from the api
    store.vragenSets = [{ id: 1 } as never];
  });

  test("prefills the contactverzoek of the first vraag without activating it", async () => {
    await store.start({ telefoonnummer: "0612345678" });

    const { huidigContactmoment } = store;
    expect(huidigContactmoment?.telefoonnummerFromUrl).toBe("0612345678");
    expect(huidigContactmoment?.huidigeVraag.contactverzoek).toMatchObject({
      telefoonnummer1: "0612345678",
      isActive: false,
    });
  });

  test("does not prefill without a number (manual start)", async () => {
    await store.start();

    expect(store.huidigContactmoment?.telefoonnummerFromUrl).toBeUndefined();
    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek.telefoonnummer1,
    ).toBe("");
  });

  test("prefills every new vraag of the contactmoment", async () => {
    await store.start({ telefoonnummer: "0612345678" });
    store.startNieuweVraag();

    expect(store.huidigContactmoment?.vragen).toHaveLength(2);
    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek.telefoonnummer1,
    ).toBe("0612345678");
  });

  test("a klant with another number does not replace the number from the url", async () => {
    await store.start({ telefoonnummer: "0612345678" });
    store.setKlant(klant(["0201234567"]));

    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek,
    ).toMatchObject({
      achternaam: "Jansen",
      telefoonnummer1: "0612345678",
    });
  });

  test("a klant with the same number: number is filled as usual", async () => {
    await store.start({ telefoonnummer: "0612345678" });
    store.setKlant(klant(["0612345678"]));

    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek.telefoonnummer1,
    ).toBe("0612345678");
  });

  test("a klant without a number keeps the number from the url", async () => {
    await store.start({ telefoonnummer: "0612345678" });
    store.setKlant(klant([]));

    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek.telefoonnummer1,
    ).toBe("0612345678");
  });

  test("without a number from the url the klant number is filled as usual", async () => {
    await store.start();
    store.setKlant(klant(["0201234567"]));

    expect(
      store.huidigContactmoment?.huidigeVraag.contactverzoek.telefoonnummer1,
    ).toBe("0201234567");
  });
});
