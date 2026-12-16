import { describe, expect, test } from "vitest";
import {
  getTelefoonnummerSelection,
  getTelefoonnummerOptions,
} from "@/features/contact/contactverzoek/formulier/telefoonnummer-selection";

describe("getTelefoonnummerOptions", () => {
  test("offers a choice when both numbers exist and differ", () => {
    expect(getTelefoonnummerOptions("0612345678", "0201234567")).toEqual({
      beller: "0612345678",
      klant: "0201234567",
    });
  });

  test("compares literally", () => {
    expect(getTelefoonnummerOptions("0612345678", "+31612345678")).toEqual({
      beller: "0612345678",
      klant: "+31612345678",
    });
  });

  test.each([
    ["equal numbers", "0612345678", "0612345678"],
    ["no number from the url", undefined, "0201234567"],
    ["empty number from the url", "", "0201234567"],
    ["no number from the klant", "0612345678", undefined],
    ["no numbers at all", undefined, undefined],
  ])("offers no choice for %s", (_, beller, klant) => {
    expect(getTelefoonnummerOptions(beller, klant)).toBeUndefined();
  });
});

describe("getTelefoonnummerSelection", () => {
  const opties = { beller: "0612345678", klant: "0201234567" };

  test("follows the number on the contactverzoek", () => {
    expect(getTelefoonnummerSelection("0612345678", opties, false)).toBe(
      "beller",
    );
    expect(getTelefoonnummerSelection("0201234567", opties, false)).toBe(
      "klant",
    );
  });

  test("a number changed elsewhere (e.g. on the afrondscherm) selects 'anders'", () => {
    expect(getTelefoonnummerSelection("0698765432", opties, false)).toBe(
      "anders",
    );
    expect(getTelefoonnummerSelection("", opties, false)).toBe("anders");
    expect(getTelefoonnummerSelection(undefined, opties, false)).toBe("anders");
  });

  test("'anders' stays selected while the employee types, even if the number equals an option", () => {
    expect(getTelefoonnummerSelection("0612345678", opties, true)).toBe(
      "anders",
    );
  });
});
