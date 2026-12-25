import { describe, expect, it } from "vitest";
import { laterExpiryOf, sameOptionAt } from "./laterExpiryOption";
import type { QuotedOptionRequest } from "./quoteStreams";

const christmasCall: QuotedOptionRequest = {
  optionId: "call-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
};

describe("the far leg of a calendar", () => {
  const beforeChristmas = Date.UTC(2026, 11, 20);

  it("is at the first expiry after the clicked one that still trades", () => {
    expect(
      laterExpiryOf("BTC", ["2027-03-26", "2026-12-25", "2027-01-29", "2026-12-04"], "2026-12-25", beforeChristmas),
    ).toBe("2027-01-29");
  });

  it("skips a later expiry whose trading is over and is missing after the last expiry", () => {
    expect(laterExpiryOf("BTC", ["2026-12-21", "2027-01-29"], "2026-12-18", Date.UTC(2026, 11, 21, 9))).toBe(
      "2027-01-29",
    );
    expect(laterExpiryOf("BTC", ["2026-12-25"], "2026-12-25", beforeChristmas)).toBeNull();
  });

  it("is the same strike and right on the later chain", () => {
    const laterChain = [
      { optionId: "call-65000", right: 0, strike: 65_000, expiryDate: "2027-01-29" },
      { optionId: "put-60000", right: 1, strike: "60000", expiryDate: "2027-01-29" },
      { optionId: "call-60000-jan", right: 0, strike: "60000.000000", expiryDate: "2027-01-29" },
    ];

    expect(sameOptionAt(laterChain, christmasCall)).toEqual({ optionId: "call-60000-jan", expiryDate: "2027-01-29" });
    expect(sameOptionAt(laterChain, { ...christmasCall, right: "Put" })).toEqual({
      optionId: "put-60000",
      expiryDate: "2027-01-29",
    });
    expect(sameOptionAt(laterChain, { ...christmasCall, strike: 70_000 })).toBeNull();
  });
});
