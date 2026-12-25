import { describe, expect, it } from "vitest";
import { daysOf, deskAtTheMoneyOf, expiryOfTermPoint, termCurveOf, yearsToExpiryOf } from "./termStructure";

describe("term structure of the volatility", () => {
  it("counts the days left of an expiry", () => {
    expect(daysOf(30 / 365)).toBe(30);
    expect(daysOf(0.0001)).toBe(0);
    expect(daysOf(-1)).toBe(0);
  });

  it("draws the at-the-money volatility from the shortest expiry to the longest, the highest at the top", () => {
    const curve = termCurveOf(
      [
        { YearsToExpiry: 0.1, AtTheMoneyVolatility: 0.6 },
        { YearsToExpiry: 0.3, AtTheMoneyVolatility: 0.5 },
        { YearsToExpiry: 0.5, AtTheMoneyVolatility: 0.55 },
      ],
      100,
      40,
    );

    expect(curve).toBe("M0.0,0.0 L50.0,40.0 L100.0,20.0");
  });

  it("draws a flat structure in the middle and nothing with fewer than two expiries", () => {
    expect(
      termCurveOf(
        [
          { YearsToExpiry: 0.1, AtTheMoneyVolatility: 0.5 },
          { YearsToExpiry: 0.2, AtTheMoneyVolatility: 0.5 },
        ],
        10,
        40,
      ),
    ).toBe("M0.0,20.0 L10.0,20.0");
    expect(termCurveOf([{ YearsToExpiry: 0.1, AtTheMoneyVolatility: 0.5 }], 10, 40)).toBe("");
  });

  it("finds the listed expiry of a point of the surface from its years to the 08:00 UTC expiry, within half a day", () => {
    const comparedAt = Date.parse("2026-12-22T10:00:00Z");
    const expiries = ["2026-12-25", "2026-12-26", "2027-01-01"];

    expect(expiryOfTermPoint("BTC", yearsToExpiryOf("BTC", "2026-12-26", comparedAt), comparedAt, expiries)).toBe(
      "2026-12-26",
    );
    expect(
      expiryOfTermPoint("BTC", yearsToExpiryOf("BTC", "2027-01-01", comparedAt) + 0.4 / 365, comparedAt, expiries),
    ).toBe("2027-01-01");
    expect(expiryOfTermPoint("BTC", yearsToExpiryOf("BTC", "2026-12-29", comparedAt), comparedAt, expiries)).toBeNull();
    expect(expiryOfTermPoint("BTC", 0.1, comparedAt, [])).toBeNull();
  });

  it("puts the desk at-the-money volatility at the market one shifted by the desk marks in points", () => {
    expect(deskAtTheMoneyOf(0.55, 3)).toBeCloseTo(0.58, 10);
    expect(deskAtTheMoneyOf(0.55, -2.5)).toBeCloseTo(0.525, 10);
  });
});
