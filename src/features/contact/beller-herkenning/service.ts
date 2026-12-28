import { parseJson, throwIfNotOk } from "@/services";
import {
  fetchSystemen,
  registryVersions,
} from "@/services/environment/fetch-systemen";
import { fetchWithSysteemId } from "@/services/fetch-with-systeem-id";
import { searchDigitaleAdressen } from "@/services/openklant2";
import {
  CodeSoortObjectId,
  DigitaalAdresTypes,
  PartijTypes,
  type Partij,
} from "@/services/openklant2/types";

export const BELLER_HERKENNING_TIMEOUT_MS = 10_000;

export type BellerHerkenning =
  | { status: "bezig" }
  | { status: "gelukt"; personen: number; bedrijven: number }
  | { status: "mislukt" };

async function findPartijIds(systeemId: string, telefoonnummer: string) {
  const ids = new Set<string>();
  let page = 1;
  let next: string | null | undefined;

  do {
    const result = await searchDigitaleAdressen({
      systeemId,
      adres: telefoonnummer,
      page: page++,
      expand: [],
    });
    next = result.next;

    for (const digitaalAdres of result.page) {
      const partijId = digitaalAdres.verstrektDoorPartij?.uuid;
      if (
        partijId &&
        digitaalAdres.adres === telefoonnummer &&
        digitaalAdres.soortDigitaalAdres === DigitaalAdresTypes.telefoonnummer
      ) {
        ids.add(partijId);
      }
    }
  } while (next);

  return [...ids];
}

function fetchPartij(systeemId: string, uuid: string): Promise<Partij> {
  return fetchWithSysteemId(
    systeemId,
    `/api/klantinteracties/api/v1/partijen/${uuid}`,
  )
    .then(throwIfNotOk)
    .then(parseJson);
}

// a key that identifies the person or company across registries,
// undefined if the partij has no BSN, KVK number or vestigingsnummer
function getKlantKey(partij: Partij) {
  const find = (codeSoortObjectId: CodeSoortObjectId) => {
    const objectId = partij.partijIdentificatoren?.find(
      (x) =>
        x?.partijIdentificator?.codeSoortObjectId === codeSoortObjectId &&
        x.partijIdentificator.objectId,
    )?.partijIdentificator.objectId;
    return objectId && `${codeSoortObjectId}:${objectId}`;
  };

  if (partij.soortPartij === PartijTypes.persoon) {
    return find(CodeSoortObjectId.bsn);
  }

  if (partij.soortPartij === PartijTypes.organisatie) {
    return (
      find(CodeSoortObjectId.vestigingsnummer) ??
      find(CodeSoortObjectId.kvkNummer)
    );
  }

  return undefined;
}

async function countKlanten(
  telefoonnummer: string,
): Promise<BellerHerkenning | undefined> {
  const systemen = (await fetchSystemen()).filter(
    (x) => x.registryVersion === registryVersions.ok2,
  );

  // without an OpenKlant 2 registry there is nothing to search, so claim nothing
  if (!systemen.length) return undefined;

  const personen = new Set<string>();
  const bedrijven = new Set<string>();

  await Promise.all(
    systemen.map(async ({ identifier }) => {
      const partijIds = await findPartijIds(identifier, telefoonnummer);
      const partijen = await Promise.all(
        partijIds.map((id) => fetchPartij(identifier, id)),
      );

      for (const partij of partijen) {
        const key = getKlantKey(partij);
        if (!key) continue;
        const set =
          partij.soortPartij === PartijTypes.persoon ? personen : bedrijven;
        set.add(key);
      }
    }),
  );

  return {
    status: "gelukt",
    personen: personen.size,
    bedrijven: bedrijven.size,
  };
}

/**
 * Counts the persons and companies that have the telefoonnummer as digitaal adres
 * in OpenKlant. Only counts are returned, no personal data is kept.
 */
export async function herkenBeller(
  telefoonnummer: string,
): Promise<BellerHerkenning | undefined> {
  let timeout: ReturnType<typeof setTimeout> | undefined;

  try {
    return await Promise.race([
      countKlanten(telefoonnummer),
      new Promise<never>((_, reject) => {
        timeout = setTimeout(reject, BELLER_HERKENNING_TIMEOUT_MS);
      }),
    ]);
  } catch {
    return { status: "mislukt" };
  } finally {
    clearTimeout(timeout);
  }
}
