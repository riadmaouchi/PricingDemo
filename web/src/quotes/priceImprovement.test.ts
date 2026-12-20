import { describe, expect, it } from "vitest";
import { priceImprovementOf } from "./priceImprovement";

describe("price improvement on a client trade", () => {
  it("is what the client saved against the price it hit: less paid on a buy, more received on a sell", () => {
    expect(priceImprovementOf({ requestId: "r", side: "Buy", price: 3_620 }, "r", "Buy", 3_615)).toBe(5);
    expect(priceImprovementOf({ requestId: "r", side: "Sell", price: 3_600 }, "r", "Sell", 3_605)).toBe(5);
    expect(priceImprovementOf({ requestId: "r", side: "Buy", price: 3_615 }, "r", "Buy", 3_615)).toBe(0);
  });

  it("knows nothing for another request, another side, or a price never seen", () => {
    expect(priceImprovementOf(null, "r", "Buy", 3_615)).toBeNull();
    expect(priceImprovementOf({ requestId: "other", side: "Buy", price: 3_620 }, "r", "Buy", 3_615)).toBeNull();
    expect(priceImprovementOf({ requestId: "r", side: "Sell", price: 3_620 }, "r", "Buy", 3_615)).toBeNull();
    expect(priceImprovementOf({ requestId: "r", side: "Buy", price: Number.NaN }, "r", "Buy", 3_615)).toBeNull();
  });
});
