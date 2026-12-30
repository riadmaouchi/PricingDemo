import { describe, expect, it } from "vitest";
import { atTheMoneyTermsOf, expectedMoveOf, termNearestAWeekOf } from "./atTheMoneyTerms";

describe("at-the-money volatility by expiry for a client", () => {
  it("reads each expiry in days, nearest first, and keeps the six nearest", () => {
    const points = [0.5, 0.01, 0.1, 1, 0.25, 2, 0.002].map((years, index) => ({
      YearsToExpiry: years,
      AtTheMoneyVolatility: 0.5 + index / 100,
    }));

    expect(atTheMoneyTermsOf(points)).toEqual([
      { days: 1, volatility: 0.56 },
      { days: 4, volatility: 0.51 },
      { days: 37, volatility: 0.52 },
      { days: 91, volatility: 0.54 },
      { days: 183, volatility: 0.5 },
      { days: 365, volatility: 0.53 },
    ]);
  });

  it("expects the move of the expiry nearest to a week, one standard deviation wide", () => {
    const week = { days: 8, volatility: 0.5 };

    expect(termNearestAWeekOf([{ days: 1, volatility: 0.9 }, week, { days: 30, volatility: 0.4 }])).toBe(week);
    expect(termNearestAWeekOf([])).toBeNull();
    expect(expectedMoveOf({ days: 365, volatility: 0.5 })).toBeCloseTo(0.5);
    expect(expectedMoveOf(week)).toBeCloseTo(0.5 * Math.sqrt(8 / 365));
  });

  it("leaves out an expiry without a time or a volatility", () => {
    expect(
      atTheMoneyTermsOf([
        { YearsToExpiry: 0, AtTheMoneyVolatility: 0.5 },
        { YearsToExpiry: 0.1, AtTheMoneyVolatility: Number.NaN },
        { YearsToExpiry: Number.NaN, AtTheMoneyVolatility: 0.5 },
        { YearsToExpiry: 0.1, AtTheMoneyVolatility: 0 },
      ]),
    ).toEqual([]);
  });
});
