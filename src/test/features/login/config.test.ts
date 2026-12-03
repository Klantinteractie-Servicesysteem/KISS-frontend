import { describe, expect, test } from "vitest";
import { buildLoginUrl } from "@/features/login/config";

describe("buildLoginUrl", () => {
  test("includes the encoded path and query as returnUrl", () => {
    expect(
      buildLoginUrl({
        pathname: "/",
        search: "?telefoonnummer=%2B31612345678",
      }),
    ).toBe(
      "/api/challenge?returnUrl=" +
        encodeURIComponent("/?telefoonnummer=%2B31612345678"),
    );
  });

  test("works without a query string", () => {
    expect(buildLoginUrl({ pathname: "/", search: "" })).toBe(
      "/api/challenge?returnUrl=%2F",
    );
  });
});
