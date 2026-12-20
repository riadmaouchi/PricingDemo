import type { StrikeRow } from "../chains/strikeRows";

export const strikesShownAroundTheMoney = 10;

export function strikesAroundTheMoney(
  rows: readonly StrikeRow[],
  reference: number,
  count = strikesShownAroundTheMoney,
): StrikeRow[] {
  if (!Number.isFinite(reference) || rows.length <= count) {
    return [...rows];
  }
  const nearest = [...rows]
    .sort((left, right) => Math.abs(left.strike - reference) - Math.abs(right.strike - reference))
    .slice(0, count);
  return nearest.sort((left, right) => left.strike - right.strike);
}

export function shownVolatility(value: number | undefined): number | null {
  return value !== undefined && Number.isFinite(value) && value > 0 ? value : null;
}

export function shownPrice(value: number | undefined): number | null {
  return value !== undefined && Number.isFinite(value) && value > 0 ? value : null;
}

export function quotesTheScreen(rows: readonly StrikeRow[]): boolean {
  return rows.some((row) =>
    [row.call, row.put].some((side) => shownPrice(side?.BidPrice) !== null || shownPrice(side?.AskPrice) !== null),
  );
}
