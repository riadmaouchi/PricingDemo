import { describe, expect, it } from "vitest";
import { forwardShownAgainst, forwardStepOf, priceDecimalsOf } from "./chainPrecision";

describe("chain precision", () => {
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

  it("rounds the forward to half the smallest strike spacing, so a DOGE forward keeps its cents", () => {
    expect(forwardStepOf([0.18, 0.175, 0.19, 0.175])).toBeCloseTo(0.0025, 12);
    expect(forwardShownAgainst(0.1812, [0.175, 0.18, 0.19])).toBeCloseTo(0.18, 12);
    expect(forwardShownAgainst(60_180, [58_000, 60_000, 62_000])).toBe(60_000);
    expect(forwardShownAgainst(60_180, [60_000])).toBe(60_180);
    expect(forwardShownAgainst(Number.NaN, [1, 2])).toBeNaN();
  });
});
