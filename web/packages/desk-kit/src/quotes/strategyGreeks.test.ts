import { describe, expect, it } from "vitest";
import type { TraderBoard } from "../chains/traderBoard";
import { strategyGreeksOf, strategyMovesOf } from "./strategyGreeks";

const board = {
  Composition: {
    OptionIds: ["c90", "p90", "c100", "p100"],
    IsCall: [true, false, true, false],
    Strikes: [90_000, 90_000, 100_000, 100_000],
  },
  MeasureNames: ["Delta", "Gamma", "Vega", "Theta"],
  Measures: [
    [0.6, -0.4, 0.3, -0.7],
    [0.00002, 0.00002, 0.00001, 0.00001],
    [300, 300, 200, 200],
    [-3_650, -3_650, -1_825, -1_825],
  ],
} as unknown as TraderBoard;

describe("greeks of a strategy the client is about to buy", () => {
  it("adds the greeks of the legs by direction, ratio and quantity, vega per volatility point and theta per day", () => {
    const callSpread = [
      { strike: 90_000, right: "Call", ratio: 1, direction: "Buy" },
      { strike: 100_000, right: "Call", ratio: 1, direction: "Sell" },
    ] as const;

    const greeks = strategyGreeksOf(callSpread, board, 2);

    expect(greeks?.delta).toBeCloseTo(0.6, 10);
    expect(greeks?.gamma).toBeCloseTo(0.00002, 10);
    expect(greeks?.vegaPerPoint).toBeCloseTo(2, 10);
    expect(greeks?.thetaPerDay).toBeCloseTo(-10, 10);
  });

  it("counts a hundred units per index contract", () => {
    const call = [{ strike: 90_000, right: "Call", ratio: 1, direction: "Buy" }] as const;

    const greeks = strategyGreeksOf(call, { ...board, UnderlyingSymbol: "SPX" }, 2);

    expect(greeks?.delta).toBeCloseTo(120, 8);
    expect(greeks?.vegaPerPoint).toBeCloseTo(600, 8);
  });

  it("tells a call from a put at the same strike and gives up when a leg is not on the board or has no value", () => {
    const put = strategyGreeksOf([{ strike: 90_000, right: "Put", ratio: 2, direction: "Buy" }], board, 1);
    expect(put?.delta).toBeCloseTo(-0.8, 10);

    expect(strategyGreeksOf([{ strike: 95_000, right: "Call", ratio: 1, direction: "Buy" }], board, 1)).toBeNull();
    const withoutVega = {
      ...board,
      Measures: [board.Measures[0], board.Measures[1], [Number.NaN, 300, 200, 200], board.Measures[3]],
    } as unknown as TraderBoard;
    expect(
      strategyGreeksOf([{ strike: 90_000, right: "Call", ratio: 1, direction: "Buy" }], withoutVega, 1),
    ).toBeNull();
  });

  it("turns the greeks into what one percent of the underlying, a volatility point and a day are worth", () => {
    const moves = strategyMovesOf({ delta: 0.5, gamma: 0.0001, vegaPerPoint: 12, thetaPerDay: -7 }, 100_000);

    expect(moves.spotMove).toBe(1_000);
    expect(moves.ifSpotRises).toBeCloseTo(550, 10);
    expect(moves.ifSpotFalls).toBeCloseTo(-450, 10);
    expect(moves.perVolatilityPoint).toBe(12);
    expect(moves.perDay).toBe(-7);
  });
});
