import { describe, expect, test } from "vitest";
import { parseTelefoonnummer } from "@/features/contact/contactmoment/use-start-from-url";

describe("parseTelefoonnummer", () => {
  test.each(["0612345678", "+31612345678", "061122334", "abcde"])(
    "returns %s as is, without validating it",
    (nummer) => {
      expect(parseTelefoonnummer(nummer)).toBe(nummer);
    },
  );

  test("trims whitespace", () => {
    expect(parseTelefoonnummer(" 0612345678 ")).toBe("0612345678");
  });

  test.each(["", "   "])("ignores blank value %j", (nummer) => {
    expect(parseTelefoonnummer(nummer)).toBeUndefined();
  });

  test("ignores non-string values", () => {
    expect(parseTelefoonnummer(undefined)).toBeUndefined();
    expect(parseTelefoonnummer(null)).toBeUndefined();
    expect(parseTelefoonnummer(["0612345678"])).toBeUndefined();
  });
});
