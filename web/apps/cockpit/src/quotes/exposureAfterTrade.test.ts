import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { BookRiskMessage, TradeRiskMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { describe, expect, it } from "vitest";
import { exposureAfterTradeOf } from "./exposureAfterTrade";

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
  PresentTraders: null,
  SignsAs: null,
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

const bookRisk = (WorstLoss: number, ResultOfAMoveOnceHedged: number): BookRiskMessage => ({
  WorstLoss,
  ResultOfAMoveOnceHedged,
});

const riskOf = (worstLossIfBuys: number, worstLossIfSells: number): TradeRiskMessage => ({
  IfClientBuys: {
    Before: bookRisk(1_000_000, -5_000),
    After: bookRisk(worstLossIfBuys, -9_000),
    IsEstimated: false,
    Refusal: null,
  },
  IfClientSells: {
    Before: bookRisk(1_000_000, -5_000),
    After: bookRisk(worstLossIfSells, -1_000),
    IsEstimated: false,
    Refusal: null,
  },
});

describe("exposure after the trade", () => {
  it("shows what each side of the client would leave the desk holding against its limits", () => {
    const exposure = exposureAfterTradeOf(pricedWith("-1500000", "-300"), desk, riskOf(4_500_000, 500_000));

    expect(exposure?.lines).toEqual([
      {
        measure: "delta",
        now: { amount: -4_000_000, share: 0.8, level: "close" },
        after: {
          Buy: { amount: -5_500_000, share: 1.1, level: "beyond" },
          Sell: { amount: -2_500_000, share: 0.5, level: "comfortable" },
        },
      },
      {
        measure: "vega",
        now: { amount: -1_000, share: 0.004, level: "comfortable" },
        after: {
          Buy: { amount: -1_300, share: 0.0052, level: "comfortable" },
          Sell: { amount: -700, share: 0.0028, level: "comfortable" },
        },
      },
      {
        measure: "hedgedMove",
        now: { amount: -5_000, share: 0, level: "comfortable" },
        after: {
          Buy: { amount: -9_000, share: 0, level: "comfortable" },
          Sell: { amount: -1_000, share: 0, level: "comfortable" },
        },
      },
      {
        measure: "worstLoss",
        now: { amount: 1_000_000, share: 0.2, level: "comfortable" },
        after: {
          Buy: { amount: 4_500_000, share: 0.9, level: "close" },
          Sell: { amount: 500_000, share: 0.1, level: "comfortable" },
        },
      },
    ]);
    expect(exposure?.change).toEqual({ Buy: "increases", Sell: "reduces" });
  });

  it("says a trade is mixed when it takes one limit closer and another further, and ignores a tenth of a point", () => {
    expect(exposureAfterTradeOf(pricedWith("-1500000", "-300"), desk, riskOf(500_000, 4_500_000))?.change).toEqual({
      Buy: "mixed",
      Sell: "mixed",
    });
    expect(exposureAfterTradeOf(pricedWith("-4000", "-200"), desk, riskOf(1_004_000, 996_000))?.change).toEqual({
      Buy: "unchanged",
      Sell: "unchanged",
    });
  });

  it("keeps the greeks and leaves the rest open until the engine has measured the trade", () => {
    const exposure = exposureAfterTradeOf(pricedWith("-1500000", "-300"), desk, null);

    expect(exposure?.lines.map((line) => line.now?.amount ?? null)).toEqual([-4_000_000, -1_000, null, null]);
    expect(exposure).toMatchObject({ change: null, refusal: { Buy: null, Sell: null }, isEstimated: false });
  });

  it("carries the refusal of each side and says when one of them is an estimate", () => {
    const risk = riskOf(6_000_000, 500_000);
    risk.IfClientBuys.Refusal = "StressLossTooLarge";
    risk.IfClientSells.IsEstimated = true;

    expect(exposureAfterTradeOf(pricedWith("-1500000", "-300"), desk, risk)).toMatchObject({
      refusal: { Buy: "StressLossTooLarge", Sell: null },
      isEstimated: true,
    });
  });

  it("counts an underlying the desk does not hold yet from zero", () => {
    const ether = { ...pricedWith("4200000", "10"), UnderlyingSymbol: "ETH" };

    expect(exposureAfterTradeOf(ether, desk, null)?.lines[0]).toMatchObject({
      now: { amount: 0 },
      after: { Buy: { amount: 4_200_000, level: "close" }, Sell: { amount: -4_200_000 } },
    });
  });

  it("says nothing before the request is valued or for a client stream", () => {
    expect(exposureAfterTradeOf(pricedWith("0", "0"), desk, null)).toBeNull();
    expect(exposureAfterTradeOf(quoteStream({ DeskPricing: null }), desk, null)).toBeNull();
  });
});
