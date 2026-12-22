import {
  handleMovedBy,
  handlePriceWithin,
  isSameHandlePrices,
  priceAtPosition,
  priceToWire,
  stepsOfKey,
} from "./priceHandles";
import { scaleRangeOf } from "./scaleOfPrices";

describe("handles of the price scale", () => {
  it("snaps a price to the tick and never lets it fall to zero", () => {
    expect(handlePriceWithin("bid", 97.4, 5, { bid: 95, ask: null })).toBe(95);
    expect(handlePriceWithin("bid", 97.6, 5, { bid: 95, ask: null })).toBe(100);
    expect(handlePriceWithin("bid", 1, 5, { bid: 95, ask: null })).toBe(5);
    expect(handlePriceWithin("ask", 0.00031, 0.0001, { bid: null, ask: 0.0005 })).toBe(0.0003);
  });

  it("never lets the bid reach the ask nor the ask reach the bid", () => {
    expect(handlePriceWithin("bid", 120, 5, { bid: 95, ask: 105 })).toBe(100);
    expect(handlePriceWithin("ask", 80, 5, { bid: 95, ask: 105 })).toBe(100);
  });

  it("moves one side by whole ticks and leaves the other alone", () => {
    expect(handleMovedBy("bid", 1, 5, { bid: 95, ask: 110 })).toEqual({ bid: 100, ask: 110 });
    expect(handleMovedBy("ask", -5, 5, { bid: 95, ask: 130 })).toEqual({ bid: 95, ask: 105 });
    expect(handleMovedBy("ask", 1, 5, { bid: 95, ask: null })).toEqual({ bid: 95, ask: null });
  });

  it("reads one tick from an arrow and five with shift, and nothing from another key", () => {
    expect([stepsOfKey("ArrowRight", false), stepsOfKey("ArrowUp", true)]).toEqual([1, 5]);
    expect([stepsOfKey("ArrowLeft", false), stepsOfKey("ArrowDown", true)]).toEqual([-1, -5]);
    expect(stepsOfKey("Enter", false)).toBe(0);
  });

  it("turns a position on the axis into a price, the ends of the axis included", () => {
    const range = scaleRangeOf([-2, 0, 3]);

    expect(range).toEqual({ lowestTicks: -3, spanInTicks: 7 });
    expect(priceAtPosition(0, 100, 5, range)).toBe(85);
    expect(priceAtPosition(1, 100, 5, range)).toBe(120);
    expect(priceAtPosition(3 / 7, 100, 5, range)).toBeCloseTo(100);
    expect(priceAtPosition(-0.5, 100, 5, range)).toBe(85);
  });

  it("writes a price with the decimals of its tick", () => {
    expect(priceToWire(95, 5)).toBe("95.00");
    expect(priceToWire(0.0003, 0.0001)).toBe("0.0003");
    expect(priceToWire(null, 5)).toBeNull();
  });

  it("compares two pairs of prices side by side", () => {
    expect(isSameHandlePrices({ bid: 95, ask: 105 }, { bid: 95, ask: 105 })).toBe(true);
    expect(isSameHandlePrices({ bid: 95, ask: 105 }, { bid: 95, ask: 110 })).toBe(false);
  });
});
