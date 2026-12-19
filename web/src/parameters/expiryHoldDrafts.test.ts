import type { UnderlyingPricingParameters } from "../chains/pricingParameters";
import { expiryHoldChangeOf, holdsOf, releaseOf } from "./expiryHoldDrafts";

const btc: UnderlyingPricingParameters = {
  underlyingSymbol: "BTC",
  volatility: 0.55,
  riskFreeRate: 0.04,
  dividendYield: 0,
  version: 9,
  updatedAt: "2026-12-19T09:00:00Z",
  forcesVolatility: false,
  forcesCarry: false,
  origin: "Calibration",
  changedBy: "market calibration",
  expiryHolds: [
    { expiryDate: "2027-01-29", volatility: 0.6, riskFreeRate: null, dividendYield: null },
    { expiryDate: "2026-12-25", volatility: null, riskFreeRate: 0.05, dividendYield: 0.01 },
  ],
};

const draft = (fields: Partial<Record<"expiryDate" | "volatility" | "riskFreeRate" | "dividendYield", string>>) => ({
  expiryDate: "2026-12-25",
  volatility: "",
  riskFreeRate: "",
  dividendYield: "",
  ...fields,
});

describe("expiry holds", () => {
  it("turns typed percentages into a hold of the expiry, in either decimal notation", () => {
    expect(expiryHoldChangeOf(draft({ volatility: "62,5" }), btc, " christmas ")).toEqual({
      volatility: 0.625,
      riskFreeRate: null,
      dividendYield: null,
      expectedVersion: 9,
      reason: "christmas",
    });
    expect(expiryHoldChangeOf(draft({ riskFreeRate: "5", dividendYield: "1.5" }), btc, "")).toEqual({
      volatility: null,
      riskFreeRate: 0.05,
      dividendYield: 0.015,
      expectedVersion: 9,
      reason: null,
    });
  });

  it("refuses a hold without an expiry, without anything held, with half a carry or with a word", () => {
    expect(expiryHoldChangeOf(draft({ expiryDate: "", volatility: "60" }), btc, "")).toBe("noExpiry");
    expect(expiryHoldChangeOf(draft({}), btc, "")).toBe("nothingHeld");
    expect(expiryHoldChangeOf(draft({ riskFreeRate: "5" }), btc, "")).toBe("halfCarry");
    expect(expiryHoldChangeOf(draft({ volatility: "lots" }), btc, "")).toBe("notANumber");
  });

  it("releases an expiry by sending nothing held, and lists holds by expiry", () => {
    expect(releaseOf(btc, " back ")).toEqual({
      volatility: null,
      riskFreeRate: null,
      dividendYield: null,
      expectedVersion: 9,
      reason: "back",
    });
    expect(holdsOf(btc).map((hold) => hold.expiryDate)).toEqual(["2026-12-25", "2027-01-29"]);
    expect(holdsOf({ ...btc, expiryHolds: null })).toEqual([]);
  });
});
