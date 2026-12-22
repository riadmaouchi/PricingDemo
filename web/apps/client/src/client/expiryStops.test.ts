import { describe, expect, it } from "vitest";
import { expiryTimelineOf } from "./expiryStops";
import type { MarkedLine } from "./portfolioMarks";

const now = Date.parse("2026-12-20T09:00:00Z");

function line(expiryDate: string, value: number | null, overrides: Partial<MarkedLine> = {}): MarkedLine {
  return {
    optionId: `${expiryDate}-${value}`,
    underlyingSymbol: "BTC",
    expiryDate,
    strike: 60_000,
    right: "Call",
    netContracts: 1,
    isExpired: false,
    mark: value,
    markSource: "market",
    value,
    delta: 0.5,
    gamma: null,
    thetaPerDay: null,
    spot: 60_000,
    vegaPerVolatilityPoint: null,
    ...overrides,
  };
}

describe("expiry timeline of a portfolio", () => {
  it("gathers the live positions by expiry, soonest first, with the days left to 08:00 UTC and their value", () => {
    expect(
      expiryTimelineOf(
        [line("2027-01-29", 300), line("2026-12-25", 100), line("2026-12-25", -40), line("2026-12-21", 5)],
        now,
      ),
    ).toEqual([
      { expiryDate: "2026-12-21", daysLeft: 1, positions: 1, value: 5 },
      { expiryDate: "2026-12-25", daysLeft: 5, positions: 2, value: 60 },
      { expiryDate: "2027-01-29", daysLeft: 40, positions: 1, value: 300 },
    ]);
  });

  it("leaves out expired positions and expiries already past, and has no value while one position has none", () => {
    expect(
      expiryTimelineOf(
        [
          line("2026-12-25", 100),
          line("2026-12-25", null),
          line("2026-12-20", 7),
          line("2026-12-27", 9, { isExpired: true }),
        ],
        now,
      ),
    ).toEqual([{ expiryDate: "2026-12-25", daysLeft: 5, positions: 2, value: null }]);
    expect(expiryTimelineOf([], now)).toEqual([]);
  });
});
