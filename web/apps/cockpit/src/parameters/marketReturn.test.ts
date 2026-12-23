import type { DeskVolatilityMarks, UnderlyingPricingParameters } from "../chains/pricingParameters";
import { areMarksNeutral, backToTheMarketOf, bySymbol, isOnTheMarket } from "./marketReturn";

const parameters: UnderlyingPricingParameters = {
  underlyingSymbol: "BTC",
  volatility: 0.55,
  riskFreeRate: 0.04,
  dividendYield: 0,
  version: 7,
  updatedAt: "2026-12-17T09:00:00Z",
  forcesVolatility: true,
  forcesCarry: false,
  origin: "Trader",
  changedBy: "alice",
};

const marks = (atTheMoneyShift: number, skewShift: number): DeskVolatilityMarks => ({
  ExpiryDate: "2026-12-25",
  AtTheMoneyShift: atTheMoneyShift,
  SkewShift: skewShift,
  Version: 3,
  Revisions: [],
});

describe("back to the market", () => {
  it("says whether a trader forces the volatility or the carry", () => {
    expect(isOnTheMarket(parameters)).toBe(false);
    expect(isOnTheMarket({ ...parameters, forcesVolatility: false, forcesCarry: true })).toBe(false);
    expect(isOnTheMarket({ ...parameters, forcesVolatility: false })).toBe(true);
  });

  it("releases both forces at the version read, keeping the values and a trimmed reason", () => {
    expect(backToTheMarketOf(parameters, "  smile is back  ")).toEqual({
      volatility: 0.55,
      riskFreeRate: 0.04,
      dividendYield: 0,
      expectedVersion: 7,
      forcesVolatility: false,
      forcesCarry: false,
      reason: "smile is back",
    });
    expect(backToTheMarketOf(parameters, "   ").reason).toBeNull();
  });

  it("says whether marks shift the market at all", () => {
    expect(areMarksNeutral(marks(0, 0))).toBe(true);
    expect(areMarksNeutral(marks(1, 0))).toBe(false);
    expect(areMarksNeutral(marks(0, -0.5))).toBe(false);
  });

  it("orders underlyings by symbol without touching the list read", () => {
    const read = [{ ...parameters, underlyingSymbol: "SOL" }, parameters, { ...parameters, underlyingSymbol: "ETH" }];

    expect(bySymbol(read).map((entry) => entry.underlyingSymbol)).toEqual(["BTC", "ETH", "SOL"]);
    expect(read[0]?.underlyingSymbol).toBe("SOL");
  });
});
