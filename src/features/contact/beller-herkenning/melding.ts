import type { BellerHerkenning } from "./service";

export type MeldingDeel = { tekst: string; vet?: boolean };

export type Melding = {
  delen: MeldingDeel[];
};

const vet = (tekst: string): MeldingDeel => ({ tekst, vet: true });

// only Dutch mobile numbers are grouped, other numbers are shown as received
export const formatTelefoonnummer = (telefoonnummer: string) =>
  telefoonnummer.replace(/^\+316(\d{4})(\d{4})$/, "+31 6 $1 $2");

export function getBellerHerkenningMelding(
  herkenning: BellerHerkenning | undefined,
  telefoonnummer = "",
): Melding | undefined {
  if (!herkenning) return undefined;

  if (herkenning.status === "bezig") {
    return { delen: [{ tekst: "Nummer van de beller opzoeken…" }] };
  }

  const nummer = vet(formatTelefoonnummer(telefoonnummer));

  if (herkenning.status === "mislukt") {
    return {
      delen: [
        vet("Nummerherkenning is niet gelukt"),
        { tekst: " voor\n" },
        nummer,
        { tekst: ". Zoek de beller handmatig." },
      ],
    };
  }

  const { personen, bedrijven } = herkenning;

  if (!personen && !bedrijven) {
    return {
      delen: [
        { tekst: "Geen persoon of bedrijf bekend bij\n" },
        nummer,
        { tekst: "." },
      ],
    };
  }

  const aantallen: MeldingDeel[] = [];
  if (personen) {
    aantallen.push(
      vet(`${personen} ${personen === 1 ? "persoon" : "personen"}`),
    );
  }
  if (bedrijven) {
    if (personen) aantallen.push({ tekst: " en " });
    aantallen.push(
      vet(`${bedrijven} ${bedrijven === 1 ? "bedrijf" : "bedrijven"}`),
    );
  }

  return { delen: [...aantallen, { tekst: " gevonden op\n" }, nummer] };
}
