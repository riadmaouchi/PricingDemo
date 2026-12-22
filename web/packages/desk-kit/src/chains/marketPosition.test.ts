import {
  bestEdgeOf,
  fairValueOf,
  isOutOfTheMoney,
  marketPositionOf,
  opportunitiesOf,
  smileOf,
  tradeSignalOf,
} from "./marketPosition";
import type { OptionSideValues, StrikeRow } from "./strikeRows";

function side(values: Partial<OptionSideValues>): OptionSideValues {
  return {
    TheoreticalValue: Number.NaN,
    Delta: Number.NaN,
    Gamma: Number.NaN,
    Vega: Number.NaN,
    Theta: Number.NaN,
    Rho: Number.NaN,
    BidPrice: Number.NaN,
    AskPrice: Number.NaN,
    BidImpliedVolatility: Number.NaN,
    MidImpliedVolatility: Number.NaN,
    AskImpliedVolatility: Number.NaN,
    MarkImpliedVolatility: Number.NaN,
    TickSize: Number.NaN,
    BidAmount: Number.NaN,
    AskAmount: Number.NaN,
    ModelVolatility: Number.NaN,
    BidVenue: Number.NaN,
    AskVenue: Number.NaN,
    DeskFairValue: Number.NaN,
    DeskVolatility: Number.NaN,
    ...values,
  };
}

describe("market position", () => {
  it("places a theoretical value above the ask in ticks, in the spread and in volatility points", () => {
    const position = marketPositionOf(
      side({ TheoreticalValue: 3_827, BidPrice: 3_600, AskPrice: 3_660, TickSize: 30, MidImpliedVolatility: 0.489 }),
      0.519,
    );

    expect(position?.versusMidInDollars).toBe(197);
    expect(position?.versusMidInTicks).toBeCloseTo(6.567, 3);
    expect(position?.placeInSpread).toBeCloseTo(3.783, 3);
    expect(position?.volatilityPointsAboveMarket).toBeCloseTo(3, 9);
  });

  it("knows nothing about a one-sided or tickless market", () => {
    const position = marketPositionOf(side({ TheoreticalValue: 100, BidPrice: 90 }), 0.5);

    expect(position?.versusMidInTicks).toBeNaN();
    expect(position?.placeInSpread).toBeNaN();
  });
});

describe("smile", () => {
  const row = (strike: number, putMid: number, callMid: number): StrikeRow => ({
    strike,
    moneyness: "at-the-money",
    put: side({ MidImpliedVolatility: putMid }),
    call: side({ MidImpliedVolatility: callMid }),
  });

  it("reads puts below the spot and calls above, as the market quotes the smile", () => {
    const points = smileOf([row(50_000, 0.6, 0.9), row(70_000, 0.9, 0.5)], 60_000);

    expect(points.map((point) => [point.strike, point.mid])).toEqual([
      [50_000, 0.6],
      [70_000, 0.5],
    ]);
  });

  it("leaves out strikes the market does not quote", () => {
    expect(smileOf([row(50_000, Number.NaN, Number.NaN)], 60_000)).toEqual([]);
  });
});

describe("trade signal", () => {
  const quoted = (values: Partial<OptionSideValues>) =>
    side({ BidPrice: 3_580, AskPrice: 3_620, BidAmount: 32.3, AskAmount: 23.1, TickSize: 5, ...values });

  it("says to buy at the ask when the model is worth more than the ask by the chosen number of ticks", () => {
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_640 }), 2)).toEqual({
      action: "buy",
      price: 3_620,
      amount: 23.1,
      edgeInDollars: 20,
      edgeInTicks: 4,
    });
  });

  it("says to sell at the bid when the model is worth less than the bid", () => {
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_565 }), 2)).toMatchObject({
      action: "sell",
      price: 3_580,
      amount: 32.3,
      edgeInTicks: 3,
    });
  });

  it("signals as soon as the model leaves the market with a zero threshold, never on the bid or ask itself", () => {
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_621 }), 0)).toMatchObject({ action: "buy", edgeInTicks: 0.2 });
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_620 }), 0)).toBeNull();
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_580 }), 0)).toBeNull();
  });

  it("stays silent inside the spread or below the threshold", () => {
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_600 }), 2)).toBeNull();
    expect(tradeSignalOf(quoted({ TheoreticalValue: 3_625 }), 2)).toBeNull();
  });

  it("never signals on a crossed market, an unknown tick or an unreliable market", () => {
    expect(tradeSignalOf(quoted({ TheoreticalValue: 4_000, BidPrice: 3_630 }), 2)).toBeNull();
    expect(tradeSignalOf(quoted({ TheoreticalValue: 4_000, TickSize: Number.NaN }), 2)).toBeNull();
    expect(tradeSignalOf(quoted({ TheoreticalValue: 4_000 }), 2, false)).toBeNull();
  });
});

describe("edge to the market", () => {
  const quoted = (values: Partial<OptionSideValues>) =>
    side({ BidPrice: 3_580, AskPrice: 3_620, BidAmount: 32.3, AskAmount: 23.1, TickSize: 5, ...values });

  it("tells how many ticks are missing before buying at the ask, inside the spread", () => {
    expect(bestEdgeOf(quoted({ TheoreticalValue: 3_610 }))).toMatchObject({
      action: "buy",
      price: 3_620,
      edgeInTicks: -2,
    });
  });

  it("points to the closer side of the market", () => {
    expect(bestEdgeOf(quoted({ TheoreticalValue: 3_590 }))).toMatchObject({
      action: "sell",
      price: 3_580,
      edgeInTicks: -2,
    });
  });

  it("uses the only side a one-sided market quotes", () => {
    expect(bestEdgeOf(quoted({ TheoreticalValue: 3_590, AskPrice: Number.NaN }))).toMatchObject({ action: "sell" });
    expect(bestEdgeOf(quoted({ TheoreticalValue: 3_590, BidPrice: 0 }))).toMatchObject({
      action: "buy",
      edgeInTicks: -6,
    });
    expect(bestEdgeOf(quoted({ TheoreticalValue: 3_590, BidPrice: 0, AskPrice: 0 }))).toBeNull();
  });

  it("ranks the options of a chain from the closest to its signal", () => {
    const row = (strike: number, callValue: number, putValue: number): StrikeRow => ({
      strike,
      moneyness: "at-the-money",
      call: quoted({ TheoreticalValue: callValue }),
      put: quoted({ TheoreticalValue: putValue }),
    });

    const ranked = opportunitiesOf([row(60_000, 3_600, 3_570), row(61_000, 3_640, 3_600)], true, 3);

    expect(ranked.map((opportunity) => [opportunity.strike, opportunity.side, opportunity.edge.edgeInTicks])).toEqual([
      [61_000, "call", 4],
      [60_000, "put", 2],
      [60_000, "call", -4],
    ]);
    expect(opportunitiesOf([row(60_000, 3_600, 3_570)], false, 3)).toEqual([]);
    expect(
      opportunitiesOf([row(60_000, 3_600, 3_570), row(61_000, 3_640, 3_600)], true, 3, 60_500).map((opportunity) => [
        opportunity.strike,
        opportunity.side,
      ]),
    ).toEqual([
      [61_000, "call"],
      [60_000, "put"],
    ]);
  });
});

describe("moneyness against the forward", () => {
  it("keeps calls struck at or above the forward and puts below it, or everything without a forward", () => {
    expect(isOutOfTheMoney(61_000, "call", 60_500)).toBe(true);
    expect(isOutOfTheMoney(60_500, "call", 60_500)).toBe(true);
    expect(isOutOfTheMoney(60_000, "call", 60_500)).toBe(false);
    expect(isOutOfTheMoney(60_000, "put", 60_500)).toBe(true);
    expect(isOutOfTheMoney(60_500, "put", 60_500)).toBe(false);
    expect(isOutOfTheMoney(10_000, "call", Number.NaN)).toBe(true);
  });
});

describe("market position at its boundaries", () => {
  const market = { TheoreticalValue: 105, BidPrice: 100, AskPrice: 110, TickSize: 5, MidImpliedVolatility: 0.5 };

  it("counts ticks only with a tick size, places in the spread only with a spread, and falls back on the chain volatility", () => {
    expect(marketPositionOf(side({ ...market, TickSize: 0 }), 0.6)?.versusMidInTicks).toBeNaN();
    expect(marketPositionOf(side({ ...market, TheoreticalValue: 110 }), 0.6)?.versusMidInTicks).toBe(1);
    expect(marketPositionOf(side({ ...market, AskPrice: 100 }), 0.6)?.placeInSpread).toBeNaN();
    expect(marketPositionOf(side({ ...market, ModelVolatility: 0 }), 0.6)?.volatilityPointsAboveMarket).toBeCloseTo(10);
    expect(marketPositionOf(side({ ...market, ModelVolatility: 0.55 }), 0.6)?.volatilityPointsAboveMarket).toBeCloseTo(
      5,
    );
    expect(marketPositionOf(null, 0.6)).toBeNull();
  });

  it("has no edge without a theoretical value or a tick size, nor on a locked market", () => {
    expect(bestEdgeOf(side({ ...market, TheoreticalValue: 0 }))).toBeNull();
    expect(bestEdgeOf(side({ ...market, TickSize: 0 }))).toBeNull();
    expect(bestEdgeOf(side({ ...market, AskPrice: 100 }))).toBeNull();
    expect(bestEdgeOf(side(market), false)).toBeNull();
    expect(bestEdgeOf(side(market))).not.toBeNull();
  });

  it("takes the only side quoted, and prefers buying when both sides are as far", () => {
    expect(bestEdgeOf(side({ ...market, AskPrice: 0 }))?.action).toBe("sell");
    expect(bestEdgeOf(side({ ...market, BidPrice: 0 }))?.action).toBe("buy");
    expect(bestEdgeOf(side(market))).toMatchObject({ action: "buy", edgeInDollars: -5, edgeInTicks: -1 });
  });

  it("signals an edge from the threshold itself, never a negative or zero edge", () => {
    const twoTicksUnder = side({ ...market, TheoreticalValue: 120, AskPrice: 110, BidPrice: 100 });

    expect(tradeSignalOf(twoTicksUnder, 2)?.edgeInTicks).toBe(2);
    expect(tradeSignalOf(twoTicksUnder, 3)).toBeNull();
    expect(tradeSignalOf(side({ ...market, TheoreticalValue: 110 }), 0)).toBeNull();
  });

  it("treats every option as out of the money without a forward", () => {
    expect([isOutOfTheMoney(60_000, "put", 0), isOutOfTheMoney(60_000, "call", 0)]).toEqual([true, true]);
    expect([isOutOfTheMoney(60_000, "put", 60_000), isOutOfTheMoney(60_000, "call", 60_000)]).toEqual([false, true]);
  });

  it("draws the smile from the call at the spot strike, and skips strikes without any market volatility", () => {
    const call = side({
      ModelVolatility: 0.5,
      BidImpliedVolatility: 0.48,
      MidImpliedVolatility: 0.5,
      AskImpliedVolatility: 0.52,
      MarkImpliedVolatility: 0.5,
    });
    const put = side({ ModelVolatility: 0.6, MidImpliedVolatility: 0.6 });
    const rows: StrikeRow[] = [
      { strike: 60_000, call, put, moneyness: "at-the-money" },
      { strike: 70_000, call: side({ ModelVolatility: 0.55 }), put: null, moneyness: "in-the-money-put" },
    ];

    expect(smileOf(rows, 60_000)).toEqual([{ strike: 60_000, model: 0.5, bid: 0.48, mid: 0.5, ask: 0.52, mark: 0.5 }]);
  });
});

describe("desk fair", () => {
  it("measures the edge and the position against the desk fair once the desk marks the chain", () => {
    const marked = side({
      TheoreticalValue: 100,
      DeskFairValue: 112,
      BidPrice: 105,
      AskPrice: 110,
      TickSize: 1,
      AskAmount: 3,
      BidAmount: 2,
      ModelVolatility: 0.5,
      DeskVolatility: 0.53,
      MidImpliedVolatility: 0.51,
    });

    expect(fairValueOf(marked)).toBe(112);
    expect(bestEdgeOf(marked)).toMatchObject({ action: "buy", edgeInTicks: 2, edgeInDollars: 2 });
    expect(marketPositionOf(marked, 0.5)).toMatchObject({ versusMidInDollars: 4.5, placeInSpread: 1.4 });
    expect(marketPositionOf(marked, 0.5)?.volatilityPointsAboveMarket).toBeCloseTo(2, 9);
  });

  it("falls back on the market theoretical value and volatility without desk marks", () => {
    const unmarked = side({
      TheoreticalValue: 100,
      DeskFairValue: Number.NaN,
      DeskVolatility: Number.NaN,
      ModelVolatility: 0.5,
      MidImpliedVolatility: 0.49,
    });

    expect(fairValueOf(unmarked)).toBe(100);
    expect(fairValueOf({ ...unmarked, DeskFairValue: 0 })).toBe(100);
    expect(marketPositionOf(unmarked, 0.5)?.volatilityPointsAboveMarket).toBeCloseTo(1, 9);
  });
});
