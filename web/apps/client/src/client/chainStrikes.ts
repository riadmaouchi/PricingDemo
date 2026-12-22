import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";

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

export const deltaBands = { all: null, liquid: [0.1, 0.9], core: [0.25, 0.75] } as const;

export type DeltaBand = keyof typeof deltaBands;

function callDeltaOf(row: StrikeRow): number | null {
  const call = row.call?.Delta;
  if (call !== undefined && Number.isFinite(call)) {
    return Math.abs(call);
  }
  const put = row.put?.Delta;
  return put !== undefined && Number.isFinite(put) ? 1 - Math.abs(put) : null;
}

export function withinDeltaBand(rows: readonly StrikeRow[], band: DeltaBand): StrikeRow[] {
  const bounds = deltaBands[band];
  if (bounds === null) {
    return [...rows];
  }
  const [lowest, highest] = bounds;
  return rows.filter((row) => {
    const delta = callDeltaOf(row);
    return delta === null || (delta >= lowest && delta <= highest);
  });
}

export type ShownSides = "both" | "call" | "put";

const narrowScreen = "(max-width: 640px)";

export function sidesShownAtFirst(): ShownSides {
  return typeof window !== "undefined" &&
    typeof window.matchMedia === "function" &&
    window.matchMedia(narrowScreen).matches
    ? "call"
    : "both";
}

export function moneyLineIndexOf(rows: readonly StrikeRow[], forward: number): number {
  if (!Number.isFinite(forward)) {
    return -1;
  }
  const firstAbove = rows.findIndex((row) => row.strike >= forward);
  return firstAbove <= 0 ? -1 : firstAbove;
}
