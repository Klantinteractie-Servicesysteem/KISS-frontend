import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  BELLER_HERKENNING_TIMEOUT_MS,
  herkenBeller,
} from "@/features/contact/beller-herkenning/service";
import { getBellerHerkenningMelding } from "@/features/contact/beller-herkenning/melding";
import { fetchSystemen } from "@/services/environment/fetch-systemen";
import { fetchWithSysteemId } from "@/services/fetch-with-systeem-id";
import { searchDigitaleAdressen } from "@/services/openklant2";

vi.mock("@/services/environment/fetch-systemen", () => ({
  fetchSystemen: vi.fn(),
  registryVersions: { ok1: "OpenKlant1", ok2: "OpenKlant2" },
}));
vi.mock("@/services/fetch-with-systeem-id", () => ({
  fetchWithSysteemId: vi.fn(),
}));
vi.mock("@/services/openklant2", () => ({ searchDigitaleAdressen: vi.fn() }));

const nummer = "0612345678";

const adres = (partijId: string | null, waarde = nummer) => ({
  adres: waarde,
  soortDigitaalAdres: "telefoonnummer",
  verstrektDoorPartij: partijId ? { uuid: partijId } : null,
});

const partij = (soortPartij: string, code?: string, objectId?: string) => ({
  soortPartij,
  partijIdentificatoren: code
    ? [{ partijIdentificator: { codeSoortObjectId: code, objectId } }]
    : [],
});

function setup(
  adressen: ReturnType<typeof adres>[],
  partijen: Record<string, ReturnType<typeof partij>> = {},
  registryVersion = "OpenKlant2",
) {
  vi.mocked(fetchSystemen).mockResolvedValue([
    { identifier: "ok", registryVersion },
  ] as any);
  vi.mocked(searchDigitaleAdressen).mockResolvedValue({
    page: adressen,
    next: null,
  } as any);
  vi.mocked(fetchWithSysteemId).mockImplementation(async (_, url) => {
    const id = url.split("/").pop() as string;
    return new Response(JSON.stringify(partijen[id]));
  });
}

describe("herkenBeller", () => {
  beforeEach(() => vi.resetAllMocks());
  afterEach(() => vi.useRealTimers());

  it("counts persons and companies, each only once", async () => {
    setup([adres("a"), adres("a"), adres("b"), adres("c"), adres("d")], {
      a: partij("persoon", "bsn", "1"),
      b: partij("persoon", "bsn", "1"),
      c: partij("organisatie", "kvk_nummer", "2"),
      d: partij("organisatie", "vestigingsnummer", "3"),
    });

    expect(await herkenBeller(nummer)).toEqual({
      status: "gelukt",
      personen: 1,
      bedrijven: 2,
    });
  });

  it("ignores partijen without BSN or KVK number, other numbers and addresses without partij", async () => {
    setup([adres("a"), adres("b"), adres(null), adres("c", `${nummer}9`)], {
      a: partij("persoon"),
      b: partij("contactpersoon", "bsn", "1"),
      c: partij("persoon", "bsn", "2"),
    });

    expect(await herkenBeller(nummer)).toEqual({
      status: "gelukt",
      personen: 0,
      bedrijven: 0,
    });
  });

  it("reports nothing without an OpenKlant 2 registry", async () => {
    setup([], {}, "OpenKlant1");

    expect(await herkenBeller(nummer)).toBeUndefined();
  });

  it("fails when OpenKlant returns an error", async () => {
    setup([]);
    vi.mocked(searchDigitaleAdressen).mockRejectedValue(new Error());

    expect(await herkenBeller(nummer)).toEqual({ status: "mislukt" });
  });

  it("cancels the lookup when OpenKlant is too slow", async () => {
    vi.useFakeTimers();
    setup([]);
    vi.mocked(searchDigitaleAdressen).mockReturnValue(new Promise(() => {}));

    const result = herkenBeller(nummer);
    await vi.advanceTimersByTimeAsync(BELLER_HERKENNING_TIMEOUT_MS);

    expect(await result).toEqual({ status: "mislukt" });
    expect(
      vi.mocked(searchDigitaleAdressen).mock.calls[0][0].signal?.aborted,
    ).toBe(true);
  });

  it("requests nothing more after the timeout", async () => {
    vi.useFakeTimers();
    setup([]);
    let answer: (value: any) => void = () => {};
    vi.mocked(searchDigitaleAdressen).mockReturnValue(
      new Promise((resolve) => (answer = resolve)),
    );

    const result = herkenBeller(nummer);
    await vi.advanceTimersByTimeAsync(BELLER_HERKENNING_TIMEOUT_MS);
    await result;
    answer({ page: [adres("a")], next: "page2" });
    await vi.advanceTimersByTimeAsync(0);

    expect(searchDigitaleAdressen).toHaveBeenCalledTimes(1);
    expect(fetchWithSysteemId).not.toHaveBeenCalled();
  });
});

describe("getBellerHerkenningMelding", () => {
  const melding = (personen: number, bedrijven: number) =>
    getBellerHerkenningMelding(
      { status: "gelukt", personen, bedrijven },
      "+31641289975",
    );

  const tekst = (personen: number, bedrijven: number) =>
    melding(personen, bedrijven)
      ?.delen.map((x) => x.tekst)
      .join("");

  it("shows the counts and the number", () => {
    expect(tekst(1, 2)).toBe(
      "1 persoon en 2 bedrijven gevonden op\n+31 6 4128 9975",
    );
    expect(tekst(3, 0)).toBe("3 personen gevonden op\n+31 6 4128 9975");
  });

  it("says the number is unknown", () => {
    expect(tekst(0, 0)).toBe(
      "Geen persoon of bedrijf bekend bij\n+31 6 4128 9975.",
    );
  });

  it("shows nothing without a lookup", () => {
    expect(getBellerHerkenningMelding(undefined)).toBeUndefined();
  });
});
