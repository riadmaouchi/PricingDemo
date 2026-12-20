import type { StrikeRow } from "../chains/strikeRows";
import { quotesTheScreen, shownPrice, shownVolatility, strikesAroundTheMoney } from "./chainStrikes";

const row = (strike: number): StrikeRow => ({ strike, call: null, put: null, moneyness: "at-the-money" });
const rows = [50, 55, 60, 65, 70, 75, 80].map((strike) => row(strike * 1_000));

describe("simple chain", () => {
  it("keeps the strikes nearest the reference, in strike order", () => {
    expect(strikesAroundTheMoney(rows, 63_000, 3).map((kept) => kept.strike)).toEqual([60_000, 65_000, 70_000]);
  });

  it("keeps every strike when there are few, or when the reference is unknown", () => {
    expect(strikesAroundTheMoney(rows, 63_000, 10)).toHaveLength(7);
    expect(strikesAroundTheMoney(rows, Number.NaN, 3)).toHaveLength(7);
  });

  it("shows only prices that exist", () => {
    expect([shownPrice(12.5), shownPrice(0), shownPrice(Number.NaN), shownPrice(undefined)]).toEqual([
      12.5,
      null,
      null,
      null,
    ]);
  });

  it("shows only a volatility the market really implies", () => {
    expect([
      shownVolatility(0.52),
      shownVolatility(0),
      shownVolatility(Number.NaN),
      shownVolatility(undefined),
    ]).toEqual([0.52, null, null, null]);
  });

  it("tells whether any strike carries a screen price", () => {
    const row = (bid: number, ask: number) =>
      ({ strike: 1, call: { BidPrice: bid, AskPrice: ask }, put: null, moneyness: "at-the-money" }) as never;

    expect(quotesTheScreen([row(Number.NaN, Number.NaN), row(0, Number.NaN)])).toBe(false);
    expect(quotesTheScreen([row(Number.NaN, Number.NaN), row(Number.NaN, 12)])).toBe(true);
    expect(quotesTheScreen([])).toBe(false);
  });
});
