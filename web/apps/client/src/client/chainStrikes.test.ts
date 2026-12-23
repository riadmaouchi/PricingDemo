import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import {
  moneyLineIndexOf,
  quotesTheScreen,
  shownPrice,
  shownVolatility,
  strikesAroundTheMoney,
  withinDeltaBand,
} from "./chainStrikes";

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

  it("keeps the strikes whose call delta lies in the band, reading the put when the call is unknown, and never hides an unvalued strike", () => {
    const row = (call: number | undefined, put: number | undefined) =>
      ({
        strike: 1,
        call: call === undefined ? null : { Delta: call },
        put: put === undefined ? null : { Delta: put },
        moneyness: "at-the-money",
      }) as never;
    const rows = [
      row(0.95, undefined),
      row(0.5, undefined),
      row(undefined, -0.3),
      row(undefined, -0.95),
      row(undefined, undefined),
    ];

    expect(withinDeltaBand(rows, "core")).toEqual([rows[1], rows[2], rows[4]]);
    expect(withinDeltaBand(rows, "all")).toEqual(rows);
  });

  it("puts the money line before the first strike at or above the forward, never at either end", () => {
    const rows = [50_000, 55_000, 60_000, 65_000].map((strike) => ({ strike }) as never);

    expect(moneyLineIndexOf(rows, 57_000)).toBe(2);
    expect(moneyLineIndexOf(rows, 40_000)).toBe(-1);
    expect(moneyLineIndexOf(rows, 70_000)).toBe(-1);
    expect(moneyLineIndexOf(rows, Number.NaN)).toBe(-1);
  });
});
