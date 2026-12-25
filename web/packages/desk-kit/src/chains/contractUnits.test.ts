import { unitsOf } from "./contractUnits";

describe("the units of a number of contracts", () => {
  it("counts a hundred units of the index per contract, and one unit of a coin", () => {
    expect(unitsOf("SPX", -3)).toBe(-300);
    expect(unitsOf("BTC", 2.5)).toBe(2.5);
  });
});
