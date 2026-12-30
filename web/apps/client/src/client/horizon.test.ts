import type { PayoffMarket } from "@pricing/desk-kit/quotes/payoffAhead";
import { describe, expect, it } from "vitest";
import { coneOf, deviationOf, onTheScale, priceScaleOf, roundStepOf } from "./horizon";

const market: PayoffMarket = {
  spot: 60_000,
  forward: 60_600,
  yearsToExpiry: 0.25,
  smile: [{ strike: 60_000, volatility: 0.4 }],
};

describe("curve the client aims on", () => {
  it("opens from the spot and widens with the square root of the time left", () => {
    const cone = coneOf(market);
    const widthAt = (index: number) => Math.log((cone[index]?.high ?? 0) / (cone[index]?.low ?? 1));

    expect(deviationOf(market)).toBeCloseTo(0.2, 10);
    expect(cone[0]).toEqual({ share: 0, low: 60_000, high: 60_000 });
    expect(widthAt(24)).toBeCloseTo(0.4, 10);
    expect(widthAt(6)).toBeCloseTo(0.2, 10);
    expect(Math.sqrt((cone[24]?.high ?? 0) * (cone[24]?.low ?? 0))).toBeCloseTo(60_600 * Math.exp(-0.02), 6);
  });

  it("keeps the past and the unlikely prices on a scale of round steps", () => {
    const scale = priceScaleOf(market, [20_000, 61_000]);

    expect(scale).toEqual({ lowest: 20_000, highest: 98_000, step: 1_000 });
    expect(priceScaleOf(market, [120_000]).highest).toBe(120_000);
    expect([0.0013, 0.8, 1, 1.2, 4, 7].map(roundStepOf)).toEqual([0.002, 1, 1, 2, 5, 10]);
  });

  it("holds the price aimed at on the scale", () => {
    const scale = { lowest: 0.1, highest: 0.3, step: 0.01 };

    expect([0.05, 0.1234, 0.9].map((price) => onTheScale(price, scale))).toEqual([0.1, 0.12, 0.3]);
  });
});
