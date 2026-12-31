import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import { describe, expect, it } from "vitest";
import { atTheMoneyVolatilityOf, changeOverADayOf, directionOf, sparklineOf } from "./spotHistory";

function rowAt(strike: number, callVolatility: number, putVolatility: number): StrikeRow {
  const side = (volatility: number) => ({ MidImpliedVolatility: volatility }) as StrikeRow["call"];
  return { strike, call: side(callVolatility), put: side(putVolatility), moneyness: "at-the-money" };
}

describe("spot of the last day", () => {
  it("goes up, down or nowhere, an unknown change showing no direction", () => {
    expect(
      [changeOverADayOf(101, 100), changeOverADayOf(99, 100), changeOverADayOf(100, 100), null].map(directionOf),
    ).toEqual(["up", "down", "flat", "flat"]);
  });

  it("measures the change against the price a day before, in amount and ratio", () => {
    expect(changeOverADayOf(110, 100)).toEqual({ amount: 10, ratio: expect.closeTo(0.1, 12) });
    expect(changeOverADayOf(90, 100)).toEqual({ amount: -10, ratio: expect.closeTo(-0.1, 12) });
  });

  it("has no change without a price a day before or without a spot", () => {
    expect(changeOverADayOf(100, null)).toBeNull();
    expect(changeOverADayOf(100, undefined)).toBeNull();
    expect(changeOverADayOf(100, 0)).toBeNull();
    expect(changeOverADayOf(Number.NaN, 100)).toBeNull();
    expect(changeOverADayOf(0, 100)).toBeNull();
  });

  it("draws the prices from left to right, the highest at the top, skipping what is not a price", () => {
    expect(sparklineOf([100, Number.NaN, 120, 110], 100, 40)).toBe("M0.0,40.0 L50.0,0.0 L100.0,20.0");
  });

  it("draws a flat day in the middle and nothing with fewer than two prices", () => {
    expect(sparklineOf([100, 100], 10, 40)).toBe("M0.0,20.0 L10.0,20.0");
    expect(sparklineOf([100], 10, 40)).toBe("");
    expect(sparklineOf([], 10, 40)).toBe("");
  });

  it("reads the at-the-money volatility on the quoted strike nearest the forward, averaging its call and put", () => {
    const rows = [
      rowAt(90, 0.6, 0.62),
      rowAt(100, 0.5, 0.52),
      rowAt(101, Number.NaN, Number.NaN),
      rowAt(110, 0.45, 0.47),
    ];

    expect(atTheMoneyVolatilityOf(rows, 101)).toBeCloseTo(0.51, 12);
    expect(atTheMoneyVolatilityOf([rowAt(100, 0.5, Number.NaN)], 100)).toBe(0.5);
  });

  it("has no at-the-money volatility without a forward or a quoted strike", () => {
    expect(atTheMoneyVolatilityOf([rowAt(100, 0.5, 0.5)], Number.NaN)).toBeNull();
    expect(atTheMoneyVolatilityOf([rowAt(100, Number.NaN, 0)], 100)).toBeNull();
    expect(atTheMoneyVolatilityOf([], 100)).toBeNull();
  });
});
