import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { measureOf, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import type { Portfolio, PortfolioLine } from "./portfolio";

export type MarkSource = "market" | "theoretical";

export type MarkedLine = PortfolioLine & {
  mark: number | null;
  markSource: MarkSource | null;
  value: number | null;
  delta: number | null;
  gamma: number | null;
  thetaPerDay: number | null;
  spot: number | null;
  vegaPerVolatilityPoint: number | null;
};

export type PortfolioValuation = {
  lines: MarkedLine[];
  value: number | null;
  profitAndLoss: number | null;
  dollarDelta: number | null;
  vegaPerVolatilityPoint: number | null;
};

export type PortfolioMove = { spotMovePercent: number; volatilityMovePoints: number; daysAhead: number };

const daysInAYear = 365;

export const chainKeyOf = (line: Pick<PortfolioLine, "underlyingSymbol" | "expiryDate">) =>
  `${line.underlyingSymbol}|${line.expiryDate}`;

const finitePositive = (value: number | undefined) =>
  value !== undefined && Number.isFinite(value) && value > 0 ? value : null;
const finite = (value: number | undefined) => (value !== undefined && Number.isFinite(value) ? value : null);

function markOf(line: PortfolioLine, board: TraderBoard | undefined): MarkedLine {
  const unmarked = {
    ...line,
    mark: null,
    markSource: null,
    value: null,
    delta: null,
    gamma: null,
    thetaPerDay: null,
    spot: null,
    vegaPerVolatilityPoint: null,
  };
  const index = board && !line.isExpired ? board.Composition.OptionIds.indexOf(line.optionId) : -1;
  if (!board || index < 0) {
    return unmarked;
  }
  const bid = finitePositive(measureOf(board, "BidPrice")[index]);
  const ask = finitePositive(measureOf(board, "AskPrice")[index]);
  const theoretical = finitePositive(measureOf(board, "TheoreticalValue")[index]);
  const mark = bid !== null && ask !== null ? (bid + ask) / 2 : theoretical;
  if (mark === null) {
    return unmarked;
  }
  const units = unitsOf(line.underlyingSymbol, line.netContracts);
  const delta = finite(measureOf(board, "Delta")[index]);
  const gamma = finite(measureOf(board, "Gamma")[index]);
  const theta = finite(measureOf(board, "Theta")[index]);
  const vega = finite(measureOf(board, "Vega")[index]);
  return {
    ...line,
    mark,
    markSource: bid !== null && ask !== null ? "market" : "theoretical",
    value: units * mark,
    delta: delta === null ? null : units * delta,
    gamma: gamma === null ? null : units * gamma,
    thetaPerDay: theta === null ? null : (units * theta) / daysInAYear,
    spot: finitePositive(board.SpotPrice),
    vegaPerVolatilityPoint: vega === null ? null : (units * vega) / 100,
  };
}

const sumOrNull = (values: (number | null)[]) =>
  values.some((value) => value === null) ? null : values.reduce<number>((total, value) => total + (value ?? 0), 0);

export function portfolioValuationOf(
  portfolio: Portfolio,
  boards: ReadonlyMap<string, TraderBoard>,
): PortfolioValuation {
  const lines = portfolio.lines.map((line) => markOf(line, boards.get(chainKeyOf(line))));
  const live = lines.filter((line) => !line.isExpired);
  const hasExpiredHoldings = lines.some((line) => line.isExpired);
  const value = sumOrNull(live.map((line) => line.value));
  return {
    lines,
    value,
    profitAndLoss: value === null || hasExpiredHoldings ? null : value - portfolio.netPremiumPaid,
    dollarDelta: sumOrNull(
      live.map((line) => (line.delta === null || line.spot === null ? null : line.delta * line.spot)),
    ),
    vegaPerVolatilityPoint: sumOrNull(live.map((line) => line.vegaPerVolatilityPoint)),
  };
}

export function portfolioMoveOf(valuation: PortfolioValuation, move: PortfolioMove): number | null {
  return sumOrNull(
    valuation.lines
      .filter((line) => !line.isExpired)
      .map((line) => {
        if (line.delta === null || line.spot === null || line.vegaPerVolatilityPoint === null) {
          return null;
        }
        const spotMove = (line.spot * move.spotMovePercent) / 100;
        return (
          line.delta * spotMove +
          0.5 * (line.gamma ?? 0) * spotMove * spotMove +
          line.vegaPerVolatilityPoint * move.volatilityMovePoints +
          (line.thetaPerDay ?? 0) * move.daysAhead
        );
      }),
  );
}

export function dayProfitAndLossOf(
  valuation: PortfolioValuation,
  spotMoveOverADayOf: (underlyingSymbol: string) => number | null,
): number | null {
  return sumOrNull(
    valuation.lines
      .filter((line) => !line.isExpired)
      .map((line) => {
        const spotMove = spotMoveOverADayOf(line.underlyingSymbol);
        if (spotMove === null || line.delta === null) {
          return null;
        }
        return line.delta * spotMove - 0.5 * (line.gamma ?? 0) * spotMove * spotMove + (line.thetaPerDay ?? 0);
      }),
  );
}

export function liveChainsOf(lines: readonly PortfolioLine[]): { underlyingSymbol: string; expiryDate: string }[] {
  const chains = new Map<string, { underlyingSymbol: string; expiryDate: string }>();
  for (const line of lines) {
    if (!line.isExpired) {
      chains.set(chainKeyOf(line), { underlyingSymbol: line.underlyingSymbol, expiryDate: line.expiryDate });
    }
  }
  return [...chains.values()];
}
