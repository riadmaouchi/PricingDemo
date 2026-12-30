import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { pricedInVolatility } from "./quoteUnits.testkit";
import { expiriesOf, openRequestsOn, priceAfter, volatilityAfter } from "./volatilityChange";
import { valueAtVolatilityOf } from "./volatilityPricing";

const now = Date.UTC(2026, 11, 1);
const single = pricedInVolatility({ ExpiryDate: "2026-12-25", Strike: "60000", TickSize: "5" });
const onlyLevel = (level: number) => ({ level, slope: 0, expiryDate: null });

function packageOf(directions: ["Buy" | "Sell", "Buy" | "Sell"], expiries: [string | null, string | null]) {
  const traced = single.DeskPricing?.PricedWith[0];
  if (!traced || !single.DeskPricing) {
    throw new Error("the request is not priced");
  }
  return {
    ...single,
    TheoreticalValue: 0,
    Bid: "-10",
    Ask: "10",
    Legs: directions.map((Direction, index) => ({
      OptionId: `leg-${index}`,
      Strike: "60000",
      Right: "Call",
      Ratio: 1,
      Direction,
      ExpiryDate: expiries[index] ?? null,
    })),
    DeskPricing: {
      ...single.DeskPricing,
      PricedWith: [0, 1].map((index) => ({ ...traced, OptionId: `leg-${index}` })),
    },
  } as QuoteStreamMessage;
}

describe("price after a change of volatility", () => {
  it("moves the fair by the vega and the two sides by whole ticks, the spread kept", () => {
    const after = priceAfter(single, onlyLevel(1), now);

    expect(after?.fair).toBeCloseTo(single.TheoreticalValue + 67.76, 0);
    expect(after).toMatchObject({ bid: 3_445, ask: 3_475 });
    expect(priceAfter(single, onlyLevel(0), now)).toMatchObject({ bid: 3_380, ask: 3_410 });
  });

  it("leaves a manual price where it is, and withdraws the side the fair goes through", () => {
    const manual = { ...single, Mode: "Manual" as const };

    expect(priceAfter(manual, onlyLevel(0.1), now)).toMatchObject({ bid: 3_380, ask: 3_410 });
    expect(priceAfter(manual, onlyLevel(1), now)).toMatchObject({ bid: 3_380, ask: null });
    expect(priceAfter(manual, onlyLevel(-1), now)).toMatchObject({ bid: null, ask: 3_410 });
  });

  it("keeps a side that is not quoted without a price, and never bids at zero", () => {
    expect(priceAfter({ ...single, Bid: null }, onlyLevel(1), now)).toMatchObject({ bid: null, ask: 3_475 });
    expect(priceAfter({ ...single, Bid: "5" }, onlyLevel(-1), now)?.bid).toBeNull();
  });

  it("leans the slope on the strike: more above the forward, less below, nothing at it", () => {
    const known = valueAtVolatilityOf(single, now);
    if (known === null) {
      throw new Error("the request has no volatility");
    }
    const slope = { level: 0, slope: 1, expiryDate: null };

    expect(volatilityAfter({ ...known, strike: known.forward }, slope)).toBeCloseTo(0.5, 12);
    expect(volatilityAfter({ ...known, strike: known.forward * Math.exp(0.1) }, slope)).toBeCloseTo(0.51, 12);
    expect(volatilityAfter({ ...known, strike: known.forward * Math.exp(-0.2) }, slope)).toBeCloseTo(0.48, 12);
  });

  it("adds the legs bought, takes off the legs sold, and moves the legs of the expiry changed only", () => {
    const spread = packageOf(["Buy", "Sell"], [null, null]);
    const calendar = packageOf(["Sell", "Buy"], ["2026-12-25", "2027-01-29"]);

    expect(priceAfter(spread, onlyLevel(1), now)).toMatchObject({ fair: 0, bid: -10, ask: 10 });
    expect(priceAfter(packageOf(["Buy", "Buy"], [null, null]), onlyLevel(1), now)?.fair).toBeCloseTo(135.5, 0);
    expect(priceAfter(calendar, { level: 1, slope: 0, expiryDate: "2026-12-25" }, now)?.fair).toBeLessThan(-60);
    expect(priceAfter(calendar, { level: 1, slope: 0, expiryDate: "2027-01-29" }, now)?.fair).toBeGreaterThan(60);
  });

  it("says nothing without the values of the engine, or beyond the volatilities an option can have", () => {
    expect(priceAfter({ ...single, DeskPricing: null }, onlyLevel(1), now)).toBeNull();
    expect(
      priceAfter({ ...packageOf(["Buy", "Sell"], [null, null]), DeskPricing: null }, onlyLevel(1), now),
    ).toBeNull();
    expect(priceAfter(single, onlyLevel(-60), now)).toBeNull();
  });
});

describe("requests a change of the desk affects", () => {
  it("counts the open requests with a leg on the expiry of the underlying", () => {
    const calendar = packageOf(["Sell", "Buy"], ["2026-12-25", "2027-01-29"]);
    const streams = [
      single,
      calendar,
      { ...single, UnderlyingSymbol: "ETH" },
      { ...single, Status: "Cancelled" as const },
      { ...single, ExpiryDate: "2027-01-29" },
    ];

    expect(openRequestsOn(streams, "BTC", "2026-12-25")).toBe(2);
    expect(openRequestsOn(streams, "BTC", "2027-01-29")).toBe(2);
    expect(expiriesOf(calendar)).toEqual(["2026-12-25", "2027-01-29"]);
    expect(expiriesOf(packageOf(["Buy", "Sell"], [null, null]))).toEqual(["2026-12-25"]);
  });
});
