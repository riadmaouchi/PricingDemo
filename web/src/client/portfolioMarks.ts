import { measureOf, type TraderBoard } from "../chains/traderBoard";
import type { Portfolio, PortfolioLine } from "./portfolio";

export type MarkSource = "market" | "theoretical";

export type MarkedLine = PortfolioLine & {
  mark: number | null;
  markSource: MarkSource | null;
  value: number | null;
  delta: number | null;
  vegaPerVolatilityPoint: number | null;
};

export type PortfolioValuation = {
  lines: MarkedLine[];
  value: number | null;
  profitAndLoss: number | null;
  delta: number | null;
  vegaPerVolatilityPoint: number | null;
};

export const chainKeyOf = (line: Pick<PortfolioLine, "underlyingSymbol" | "expiryDate">) =>
  `${line.underlyingSymbol}|${line.expiryDate}`;

const finitePositive = (value: number | undefined) =>
  value !== undefined && Number.isFinite(value) && value > 0 ? value : null;
const finite = (value: number | undefined) => (value !== undefined && Number.isFinite(value) ? value : null);

function markOf(line: PortfolioLine, board: TraderBoard | undefined): MarkedLine {
  const unmarked = { ...line, mark: null, markSource: null, value: null, delta: null, vegaPerVolatilityPoint: null };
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
  const delta = finite(measureOf(board, "Delta")[index]);
  const vega = finite(measureOf(board, "Vega")[index]);
  return {
    ...line,
    mark,
    markSource: bid !== null && ask !== null ? "market" : "theoretical",
    value: line.netContracts * mark,
    delta: delta === null ? null : line.netContracts * delta,
    vegaPerVolatilityPoint: vega === null ? null : (line.netContracts * vega) / 100,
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
    delta: sumOrNull(live.map((line) => line.delta)),
    vegaPerVolatilityPoint: sumOrNull(live.map((line) => line.vegaPerVolatilityPoint)),
  };
}

export function liveChainsOf(portfolio: Portfolio): { underlyingSymbol: string; expiryDate: string }[] {
  const chains = new Map<string, { underlyingSymbol: string; expiryDate: string }>();
  for (const line of portfolio.lines) {
    if (!line.isExpired) {
      chains.set(chainKeyOf(line), { underlyingSymbol: line.underlyingSymbol, expiryDate: line.expiryDate });
    }
  }
  return [...chains.values()];
}
