export type TelefoonnummerSelection = "beller" | "klant" | "anders";

export type TelefoonnummerOptions = {
  // the number from the url
  beller: string;
  // the number from the persoonsgegevens of the selected klant
  klant: string;
};


// only return when there is both a number of the caller and a number of the klant (and they're different)
export function getTelefoonnummerOptions(
  nummerVanBeller?: string,
  nummerUitPersoonsgegevens?: string,
): TelefoonnummerOptions | undefined {
  if (!nummerVanBeller || !nummerUitPersoonsgegevens) return undefined;
  if (nummerVanBeller === nummerUitPersoonsgegevens) return undefined;
  return { beller: nummerVanBeller, klant: nummerUitPersoonsgegevens };
}

export function getTelefoonnummerSelection(
  telefoonnummer: string | undefined,
  opties: TelefoonnummerOptions,
  andersActief: boolean,
): TelefoonnummerSelection {
  if (andersActief) return "anders";
  if (telefoonnummer === opties.beller) return "beller";
  if (telefoonnummer === opties.klant) return "klant";
  return "anders";
}
