import { describe, expect, it } from "vitest";
import { deskResultBetweenPath, deskResultOf } from "./deskResult";

const bitcoin = { underlyingSymbol: "BTC", result: 120, optionsMeasured: 3, optionsNotMeasured: 1 };
const ether = { underlyingSymbol: "ETH", result: -20, optionsMeasured: 2, optionsNotMeasured: 0 };
const unmeasured = { underlyingSymbol: "SOL", result: null, optionsMeasured: 0, optionsNotMeasured: 2 };

describe("result of the desk", () => {
  it("adds up the underlyings and tells how many options it measured", () => {
    expect(deskResultOf([bitcoin, ether, unmeasured])).toEqual({ amount: 100, optionsMeasured: 5, options: 8 });
  });

  it("is unknown when no option was measured, and zero when the desk held none", () => {
    expect(deskResultOf([unmeasured])).toEqual({ amount: null, optionsMeasured: 0, options: 2 });
    expect(deskResultOf([])).toEqual({ amount: 0, optionsMeasured: 0, options: 0 });
  });

  it("asks for the period in universal time", () => {
    expect(deskResultBetweenPath(Date.UTC(2026, 11, 28), Date.UTC(2026, 11, 28, 9))).toBe(
      "/api/positions/result?from=2026-12-28T00%3A00%3A00.000Z&to=2026-12-28T09%3A00%3A00.000Z",
    );
  });
});
