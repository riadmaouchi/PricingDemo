import { describe, expect, it } from "vitest";
import { feesInBasisPointsOf, hedgesWithFeesOf, totalFeesOf } from "./executionFees";
import { hedgeOf } from "./hedgeOrderMessages.testkit";

describe("fees of the hedges", () => {
  it("compare the fees with the amount traded, in basis points", () => {
    expect(feesInBasisPointsOf(200, 1, 50_000)).toBeCloseTo(40, 10);
    expect(feesInBasisPointsOf(200, 2, 50_000)).toBeCloseTo(20, 10);
    expect(feesInBasisPointsOf(0, 0, 50_000)).toBeNull();
  });

  it("keep only the hedges filled on order books, which alone carry fees, and add them up", () => {
    const onBooks = hedgeOf({ HedgeId: "books", Fees: "200.5" });
    const atTheSpot = hedgeOf({ HedgeId: "spot", Fees: "0", Shares: [] });

    expect(hedgesWithFeesOf([onBooks, atTheSpot])).toEqual([onBooks]);
    expect(hedgesWithFeesOf(null)).toEqual([]);
    expect(totalFeesOf([onBooks, hedgeOf({ Fees: "99.5" })])).toBe(300);
    expect(totalFeesOf([])).toBe(0);
  });
});
