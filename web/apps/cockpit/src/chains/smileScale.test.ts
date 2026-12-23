import type { SmilePoint } from "@pricing/desk-kit/chains/marketPosition";
import { describe, expect, it } from "vitest";
import { clippedQuotesOf, isClipped, smileRangeOf } from "./smileScale";

const point = (strike: number, mark: number, model: number, bid = Number.NaN, ask = Number.NaN): SmilePoint =>
  ({ strike, bid, ask, mid: (bid + ask) / 2, mark, model }) as SmilePoint;

describe("vertical scale of the smile", () => {
  it("frames the venue marks and the model, so one wide wing quote no longer flattens the curve", () => {
    const points = [point(36_000, 0.9, 0.85, 0.5, 3), point(47_000, 0.5, 0.52), point(54_000, 0.8, 0.82)];

    const range = smileRangeOf(points, 0.53);

    expect(range?.min).toBeCloseTo(0.5 - 0.06, 10);
    expect(range?.max).toBeCloseTo(0.9 + 0.06, 10);
    expect(isClipped(3, range)).toBe(true);
    expect(isClipped(0.7, range)).toBe(false);
  });

  it("keeps a visible band around a flat smile and never goes below zero", () => {
    const range = smileRangeOf([point(47_000, 0.5, 0.5)], 0.5);

    expect(range?.min).toBeCloseTo(0.475, 10);
    expect(range?.max).toBeCloseTo(0.525, 10);
    expect(smileRangeOf([point(47_000, 0.01, 0.2)], Number.NaN)?.min).toBe(0);
  });

  it("leaves the chart to its own scale when there is nothing to frame", () => {
    expect(smileRangeOf([point(47_000, Number.NaN, Number.NaN)], Number.NaN)).toBeNull();
    expect(smileRangeOf([], 0)).toBeNull();
    expect(isClipped(3, null)).toBe(false);
    expect(isClipped(Number.NaN, { min: 0, max: 1 })).toBe(false);
  });

  it("names each strike whose bid, mid or ask lies beyond the scale, once per edge, so the chart marks it there", () => {
    const points = [
      point(36_000, 0.9, 0.85, 0.2, 3),
      point(47_000, 0.5, 0.52, 0.49, 0.51),
      point(54_000, 0.8, 0.82, 0.79, 2.5),
    ];
    const range = smileRangeOf(points, 0.53);

    expect(clippedQuotesOf(points, range)).toEqual([
      { strike: 36_000, side: "below" },
      { strike: 36_000, side: "above" },
      { strike: 54_000, side: "above" },
    ]);
    expect(clippedQuotesOf(points, null)).toEqual([]);
  });
});
