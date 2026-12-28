import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { describe, expect, it } from "vitest";
import { exposuresAfterTradeOf } from "./exposureAfterTrade";

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [{ UnderlyingSymbol: "BTC", DollarDelta: "-4000000", VegaPerVolatilityPoint: "-1000" }],
  NetVegaPerVolatilityPoint: "-1000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  WorstStressLoss: "0",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: null,
};

const pricedWith = (delta: string, vega: string) =>
  quoteStream({
    UnderlyingSymbol: "BTC",
    DeskPricing: { VolatilityShift: 0, PricedWith: [], DeskDollarDeltaIfClientBuys: delta, DeskVegaIfClientBuys: vega },
  });

describe("exposure after the trade", () => {
  it("shows what each side of the client would leave the desk holding against its limits", () => {
    const [buys, sells] = exposuresAfterTradeOf(pricedWith("-1500000", "-300"), desk) ?? [];

    expect(buys).toEqual({
      side: "Buy",
      addedDelta: -1_500_000,
      deltaAfter: -5_500_000,
      deltaLevel: "beyond",
      deltaShare: 1.1,
      addedVega: -300,
      vegaAfter: -1_300,
      vegaLevel: "comfortable",
      vegaShare: 0.0052,
    });
    expect(sells).toMatchObject({
      side: "Sell",
      addedDelta: 1_500_000,
      deltaAfter: -2_500_000,
      deltaLevel: "comfortable",
    });
  });

  it("counts an underlying the desk does not hold yet from zero", () => {
    const [buys] = exposuresAfterTradeOf({ ...pricedWith("4200000", "10"), UnderlyingSymbol: "ETH" }, desk) ?? [];

    expect(buys).toMatchObject({ deltaAfter: 4_200_000, deltaLevel: "close" });
  });

  it("says nothing before the request is valued or for a client stream", () => {
    expect(exposuresAfterTradeOf(pricedWith("0", "0"), desk)).toBeNull();
    expect(exposuresAfterTradeOf(quoteStream({ DeskPricing: null }), desk)).toBeNull();
  });
});
