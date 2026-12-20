import { describe, expect, it } from "vitest";
import { applyTraderBoardMessage, type TraderBoard } from "../chains/traderBoard";
import { type MeasureValues, traderBoardMessage } from "../chains/traderBoardMessages.testkit";
import type { Portfolio, PortfolioLine } from "./portfolio";
import { chainKeyOf, liveChainsOf, portfolioMoveOf, portfolioValuationOf } from "./portfolioMarks";

function boardOf(values: MeasureValues): TraderBoard {
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      Composition: { OptionIds: ["c-50", "p-50"], IsCall: [true, false], Strikes: [50_000, 50_000] },
      values,
    }),
  );
  if (!("board" in application)) {
    throw new Error("the test board was not applied");
  }
  return application.board;
}

const line = (overrides: Partial<PortfolioLine>): PortfolioLine => ({
  optionId: "c-50",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 50_000,
  right: "Call",
  netContracts: 2,
  isExpired: false,
  ...overrides,
});

const portfolioOf = (lines: PortfolioLine[], netPremiumPaid: number): Portfolio => ({
  lines,
  netPremiumPaid,
  trades: lines.length,
});

describe("valuation of a client portfolio", () => {
  it("marks each position at the market mid, sums value, delta and vega, and tells the profit against the premium paid", () => {
    const board = boardOf({
      BidPrice: [1_000, 400],
      AskPrice: [1_100, 450],
      TheoreticalValue: [1_040, 430],
      Delta: [0.55, -0.45],
      Vega: [40, 40],
    });
    const portfolio = portfolioOf([line({}), line({ optionId: "p-50", right: "Put", netContracts: -1 })], 1_500);

    const valuation = portfolioValuationOf(portfolio, new Map([[chainKeyOf(line({})), board]]));

    expect(valuation.lines.map((marked) => [marked.mark, marked.markSource, marked.value])).toEqual([
      [1_050, "market", 2_100],
      [425, "market", -425],
    ]);
    expect(valuation.value).toBe(1_675);
    expect(valuation.profitAndLoss).toBe(175);
    expect(valuation.dollarDelta).toBeCloseTo(1.55 * board.SpotPrice, 6);
    expect(valuation.vegaPerVolatilityPoint).toBeCloseTo(0.4, 10);
  });

  it("falls back to the theoretical value when the market is one-sided, and says so", () => {
    const board = boardOf({ BidPrice: [0, 400], AskPrice: [1_100, 450], TheoreticalValue: [1_040, 430] });

    const [marked] = portfolioValuationOf(portfolioOf([line({})], 0), new Map([[chainKeyOf(line({})), board]])).lines;

    expect([marked?.mark, marked?.markSource]).toEqual([1_040, "theoretical"]);
  });

  it("leaves totals unknown while a chain has not arrived, and the profit unknown while an expired position is held", () => {
    const portfolio = portfolioOf([line({})], 1_000);
    const waiting = portfolioValuationOf(portfolio, new Map());

    expect([waiting.value, waiting.profitAndLoss, waiting.lines[0]?.mark]).toEqual([null, null, null]);

    const board = boardOf({ BidPrice: [1_000, 400], AskPrice: [1_100, 450] });
    const withExpired = portfolioValuationOf(
      portfolioOf([line({}), line({ optionId: "old", expiryDate: "2026-11-27", isExpired: true })], 1_000),
      new Map([[chainKeyOf(line({})), board]]),
    );

    expect([withExpired.value, withExpired.profitAndLoss]).toEqual([2_100, null]);
    expect(withExpired.lines[1]?.mark).toBeNull();
  });

  it("marks nothing for an option the chain does not list and follows only the chains of live positions", () => {
    const board = boardOf({ BidPrice: [1_000, 400], AskPrice: [1_100, 450] });
    const portfolio = portfolioOf(
      [
        line({ optionId: "unknown" }),
        line({ expiryDate: "2027-01-29" }),
        line({ expiryDate: "2026-11-27", isExpired: true }),
      ],
      0,
    );

    expect(portfolioValuationOf(portfolio, new Map([[chainKeyOf(line({})), board]])).lines[0]?.mark).toBeNull();
    expect(liveChainsOf(portfolio)).toEqual([
      { underlyingSymbol: "BTC", expiryDate: "2026-12-25" },
      { underlyingSymbol: "BTC", expiryDate: "2027-01-29" },
    ]);
  });

  it("moves the portfolio with the spot of each underlying and the volatility, second order in spot", () => {
    const board = boardOf({
      BidPrice: [1_000, 400],
      AskPrice: [1_100, 450],
      Delta: [0.55, -0.45],
      Gamma: [0.0001, 0.0001],
      Vega: [40, 40],
    });
    const portfolio = portfolioOf([line({}), line({ optionId: "p-50", right: "Put", netContracts: -1 })], 0);
    const valuation = portfolioValuationOf(portfolio, new Map([[chainKeyOf(line({})), board]]));
    const spotMove = board.SpotPrice * 0.05;

    expect(portfolioMoveOf(valuation, { spotMovePercent: 5, volatilityMovePoints: -2, daysAhead: 0 })).toBeCloseTo(
      1.55 * spotMove + 0.5 * 0.0001 * spotMove * spotMove - 2 * 0.4,
      6,
    );
    expect(portfolioMoveOf(valuation, { spotMovePercent: 0, volatilityMovePoints: 0, daysAhead: 0 })).toBe(0);
    expect(
      portfolioMoveOf(portfolioValuationOf(portfolio, new Map()), {
        spotMovePercent: 5,
        volatilityMovePoints: 0,
        daysAhead: 0,
      }),
    ).toBeNull();
  });

  it("lets the time pass by the theta of each position, per day", () => {
    const board = boardOf({
      BidPrice: [1_000, 400],
      AskPrice: [1_100, 450],
      Delta: [0.55, -0.45],
      Vega: [40, 40],
      Theta: [-730, -365],
    });
    const portfolio = portfolioOf([line({}), line({ optionId: "p-50", right: "Put", netContracts: -1 })], 0);
    const valuation = portfolioValuationOf(portfolio, new Map([[chainKeyOf(line({})), board]]));

    expect(portfolioMoveOf(valuation, { spotMovePercent: 0, volatilityMovePoints: 0, daysAhead: 3 })).toBeCloseTo(
      3 * ((2 * -730) / 365 + (-1 * -365) / 365),
      9,
    );
  });
});
