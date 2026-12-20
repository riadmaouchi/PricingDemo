import { describe, expect, it } from "vitest";
import { deltaHedgeOf, smallestHedgeInDollars } from "./deltaHedge";

describe("delta hedge the desk is proposed", () => {
  it("sells the underlying against a long delta and buys it against a short one, in units at the spot", () => {
    expect(deltaHedgeOf(33_783, 46_920)).toEqual({ side: "Sell", units: 33_783 / 46_920, dollars: 33_783 });
    expect(deltaHedgeOf(-9_384, 46_920)).toEqual({ side: "Buy", units: 0.2, dollars: 9_384 });
  });

  it("proposes nothing below the smallest hedge worth a trade, without a spot, or without a delta", () => {
    expect(deltaHedgeOf(smallestHedgeInDollars - 1, 46_920)).toBeNull();
    expect(deltaHedgeOf(-(smallestHedgeInDollars - 1), 46_920)).toBeNull();
    expect(deltaHedgeOf(smallestHedgeInDollars, 46_920)?.side).toBe("Sell");
    expect(deltaHedgeOf(33_783, null)).toBeNull();
    expect(deltaHedgeOf(33_783, 0)).toBeNull();
    expect(deltaHedgeOf(Number.NaN, 46_920)).toBeNull();
  });
});
