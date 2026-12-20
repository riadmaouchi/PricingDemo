import { describe, expect, it } from "vitest";
import { daysOf, termCurveOf } from "./termStructure";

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
});
