import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { type MeasureValues, traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { describe, expect, it } from "vitest";
import {
  type DeskPosition,
  marksEffectOf,
  positionMarksOf,
  profitAndLossExplainOf,
  type ValuationPoint,
  valuationPointOf,
} from "./positionMarks";

function boardOf(values: MeasureValues, spot = 60_000, valuedAt = 1_000): TraderBoard {
  const message = traderBoardMessage({ SpotPrice: spot, ValuedAtUnixMilliseconds: valuedAt, values });
  message.Composition = { OptionIds: ["call", "put"], IsCall: [true, false], Strikes: [60_000, 60_000] };
  const application = applyTraderBoardMessage(null, message);
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

function position(overrides: Partial<DeskPosition> = {}): DeskPosition {
  return {
    optionId: "call",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 60_000,
    right: "Call",
    netQuantity: 2,
    averageOpenPrice: 3_000,
    realizedProfitAndLoss: 0,
    tradeCount: 1,
    lastTradedAt: null,
    ...overrides,
  };
}

function point(options: ValuationPoint["options"], spot = 60_000, valuedAt = 0): ValuationPoint {
  return { spot, valuedAt, options };
}

const option = (overrides: Partial<ValuationPoint["options"][string]> = {}) => ({
  theoretical: 3_000,
  deskFair: 3_100,
  delta: 0.5,
  gamma: 0.0001,
  vega: 7_000,
  theta: -36_500,
  modelVolatility: 0.55,
  ...overrides,
});

describe("position marks", () => {
  it("marks an option at the mid of the market, at its theoretical value and at the desk fair", () => {
    const board = boardOf({
      BidPrice: [3_000, 1_900],
      AskPrice: [3_100, 2_100],
      TheoreticalValue: [3_040, 2_000],
      DeskFairValue: [3_090, Number.NaN],
    });

    expect(positionMarksOf(board, "call")).toEqual({ market: 3_050, theoretical: 3_040, deskFair: 3_090 });
    expect(positionMarksOf(board, "put")).toEqual({ market: 2_000, theoretical: 2_000, deskFair: 2_000 });
  });

  it("has no market without a two-way price, and nothing for an option the board does not list", () => {
    const board = boardOf({ BidPrice: [0, 1_900], AskPrice: [3_100, 2_100], TheoreticalValue: [3_040, 2_000] });

    expect(positionMarksOf(board, "call").market).toBeNaN();
    expect(Object.values(positionMarksOf(board, "elsewhere")).every(Number.isNaN)).toBe(true);
    expect(Object.values(positionMarksOf(null, "call")).every(Number.isNaN)).toBe(true);
  });

  it("measures what the desk marks add to a position over the market theoretical value", () => {
    expect(marksEffectOf(position({ netQuantity: -3 }), { market: 3_050, theoretical: 3_040, deskFair: 3_090 })).toBe(
      -150,
    );
  });

  it("measures the desk marks of an index position over the hundred units of each contract", () => {
    const marks = { market: 3_050, theoretical: 3_040, deskFair: 3_090 };

    expect(marksEffectOf(position({ underlyingSymbol: "SPX", netQuantity: -3 }), marks)).toBe(-15_000);
  });
});

describe("profit and loss explain", () => {
  it("reads the valuation of every option of a board", () => {
    const board = boardOf(
      {
        TheoreticalValue: [3_000, 2_000],
        DeskFairValue: [3_100, 2_050],
        Delta: [0.5, -0.5],
        Gamma: [0.0001, 0.0001],
        Vega: [7_000, 7_000],
        Theta: [-36_500, -36_500],
        ModelVolatility: [0.55, 0.56],
      },
      61_000,
      5_000,
    );

    const valuation = valuationPointOf(board);

    expect([valuation.spot, valuation.valuedAt]).toEqual([61_000, 5_000]);
    expect(valuation.options.put).toEqual({
      theoretical: 2_000,
      deskFair: 2_050,
      delta: -0.5,
      gamma: 0.0001,
      vega: 7_000,
      theta: -36_500,
      modelVolatility: 0.56,
    });
  });

  it("splits the move of a position into delta, gamma, vega, theta and marks, leaving the rest unexplained", () => {
    const oneDay = 24 * 60 * 60 * 1000;
    const reference = point({ call: option() });
    const current = point(
      {
        call: option({
          theoretical: 3_000 + 50 + 0.5 + 70 - 100,
          deskFair: 3_000 + 50 + 0.5 + 70 - 100 + 120,
          modelVolatility: 0.56,
        }),
      },
      60_100,
      oneDay,
    );

    const explain = profitAndLossExplainOf([position()], reference, current);

    expect(explain.delta).toBeCloseTo(2 * 0.5 * 100);
    expect(explain.gamma).toBeCloseTo(2 * 0.5 * 0.0001 * 100 * 100);
    expect(explain.vega).toBeCloseTo(2 * 7_000 * 0.01);
    expect(explain.theta).toBeCloseTo(2 * -100);
    expect(explain.marks).toBeCloseTo(2 * (120 - 100));
    expect(explain.total).toBeCloseTo(2 * (3_000 + 50 + 0.5 + 70 - 100 + 120 - 3_100));
    expect(explain.unexplained).toBeCloseTo(
      explain.total - (explain.delta + explain.gamma + explain.vega + explain.theta + explain.marks),
    );
    expect(explain.unexplained).toBeCloseTo(0);
    expect(explain.positionsExplained).toBe(1);
  });

  it("explains an index position over the hundred units of each contract", () => {
    const reference = point({ call: option() });
    const current = point(
      { call: option({ theoretical: 3_500, deskFair: 3_620, modelVolatility: 0.56 }) },
      61_000,
      1e9,
    );
    const coin = profitAndLossExplainOf([position()], reference, current);
    const index = profitAndLossExplainOf([position({ underlyingSymbol: "SPX" })], reference, current);

    for (const part of ["delta", "gamma", "vega", "theta", "marks", "unexplained", "total"] as const) {
      expect(coin[part]).not.toBe(0);
      expect(index[part]).toBeCloseTo(100 * coin[part], 4);
    }
    expect(index.positionsExplained).toBe(1);
  });

  it("explains a short position with the opposite sign", () => {
    const reference = point({ call: option() });
    const current = point({ call: option({ theoretical: 3_050, deskFair: 3_150 }) }, 60_100);

    const explain = profitAndLossExplainOf([position({ netQuantity: -1 })], reference, current);

    expect(explain.delta).toBeCloseTo(-50);
    expect(explain.total).toBeCloseTo(-50);
  });

  it("leaves out flat positions, options missing from either valuation and options without greeks", () => {
    const reference = point({ call: option(), put: option({ delta: Number.NaN }) });
    const current = point({ call: option({ deskFair: 3_200 }), put: option() }, 60_100);

    const explain = profitAndLossExplainOf(
      [position({ netQuantity: 0 }), position({ optionId: "put" }), position({ optionId: "elsewhere" })],
      reference,
      current,
    );

    expect(explain).toEqual({
      delta: 0,
      gamma: 0,
      vega: 0,
      theta: 0,
      marks: 0,
      unexplained: 0,
      total: 0,
      positionsExplained: 0,
    });
  });

  it("adds up the positions it explains", () => {
    const reference = point({ call: option(), put: option() });
    const current = point({ call: option({ deskFair: 3_110 }), put: option({ deskFair: 3_120 }) });

    const explain = profitAndLossExplainOf(
      [position(), position({ optionId: "put", netQuantity: 1 })],
      reference,
      current,
    );

    expect(explain.total).toBeCloseTo(2 * 10 + 20);
    expect(explain.positionsExplained).toBe(2);
  });
});
