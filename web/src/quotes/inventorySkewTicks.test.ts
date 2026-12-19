import { inventorySkewOf } from "./inventorySkewTicks";

describe("inventory skew", () => {
  it("lowers the prices while the desk is long, to sell, and raises them while it is short, to buy back", () => {
    expect(inventorySkewOf(4)).toBe(-1);
    expect(inventorySkewOf(-4)).toBe(1);
    expect(inventorySkewOf(15)).toBe(-2);
  });

  it("is at most three ticks, and nothing without a position", () => {
    expect(inventorySkewOf(500)).toBe(-3);
    expect(inventorySkewOf(-500)).toBe(3);
    expect(inventorySkewOf(0)).toBe(0);
    expect(inventorySkewOf(Number.NaN)).toBe(0);
  });
});
