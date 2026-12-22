import { describe, expect, it } from "vitest";
import { forwardShownAgainst, forwardStepOf, priceDecimalsOf, shownPriceDecimalsOf } from "./chainPrecision";

describe("chain precision", () => {
  it("shows a price of one or more with at most four decimals, whatever its tick, and a smaller price with every decimal of its tick", () => {
    expect(shownPriceDecimalsOf(2_761.6225, 0.00000001)).toBe(4);
    expect(shownPriceDecimalsOf(-1, 0.00001)).toBe(4);
    expect(shownPriceDecimalsOf(2_761.6, 0.1)).toBe(2);
    expect(shownPriceDecimalsOf(0.0012, 0.0001)).toBe(4);
    expect(shownPriceDecimalsOf(0.00000123, 0.00000001)).toBe(8);
  });

  it("shows a price with the decimals of its tick, never fewer than cents", () => {
    expect(priceDecimalsOf(5)).toBe(2);
    expect(priceDecimalsOf(0.0001)).toBe(4);
    expect(priceDecimalsOf(0.00005)).toBe(5);
    expect(priceDecimalsOf(0.1)).toBe(2);
    expect(priceDecimalsOf(Number.NaN)).toBe(2);
    expect(priceDecimalsOf(0)).toBe(2);
    expect(priceDecimalsOf(null)).toBe(2);
    expect(priceDecimalsOf(1e-12)).toBe(8);
  });

  it("reads a tick converted from the underlying, which is never a round number of dollars, to a hundredth of a tick", () => {
    expect(priceDecimalsOf(0.0005 * 45_123.45)).toBe(2);
    expect(priceDecimalsOf(0.0001 * 3_012.37)).toBe(3);
    expect(priceDecimalsOf(0.0001 * 0.2137)).toBe(7);
    expect(shownPriceDecimalsOf(2_761.6225, 0.0005 * 45_123.45)).toBe(2);
  });

  it("rounds the forward to half the smallest strike spacing, so a DOGE forward keeps its cents", () => {
    expect(forwardStepOf([0.18, 0.175, 0.19, 0.175])).toBeCloseTo(0.0025, 12);
    expect(forwardShownAgainst(0.1812, [0.175, 0.18, 0.19])).toBeCloseTo(0.18, 12);
    expect(forwardShownAgainst(60_180, [58_000, 60_000, 62_000])).toBe(60_000);
    expect(forwardShownAgainst(60_180, [60_000])).toBe(60_180);
    expect(forwardShownAgainst(Number.NaN, [1, 2])).toBeNaN();
  });
});
