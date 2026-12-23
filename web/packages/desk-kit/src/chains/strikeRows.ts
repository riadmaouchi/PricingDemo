import { measureOf, type OptionMeasure, optionMeasures, type TraderBoard } from "./traderBoard";

export type OptionSideValues = Record<OptionMeasure, number>;

export type StrikeRow = {
  strike: number;
  call: OptionSideValues | null;
  put: OptionSideValues | null;
  callOptionId?: string | undefined;
  putOptionId?: string | undefined;
  moneyness: "in-the-money-call" | "at-the-money" | "in-the-money-put";
};

const atTheMoneyTolerance = 0.005;

export function classifyMoneyness(strike: number, spotPrice: number): StrikeRow["moneyness"] {
  const relativeDistance = (strike - spotPrice) / spotPrice;
  if (Math.abs(relativeDistance) <= atTheMoneyTolerance) {
    return "at-the-money";
  }
  return strike < spotPrice ? "in-the-money-call" : "in-the-money-put";
}

const traderConventionScale: Partial<Record<OptionMeasure, number>> = {
  Vega: 1 / 100,
  Theta: 1 / 365,
  Rho: 1 / 100,
};

function sideValuesAt(board: TraderBoard, optionIndex: number): OptionSideValues {
  return Object.fromEntries(
    optionMeasures.map((measure) => [
      measure,
      (measureOf(board, measure)[optionIndex] ?? Number.NaN) * (traderConventionScale[measure] ?? 1),
    ]),
  ) as OptionSideValues;
}

export function marketMidOf(values: OptionSideValues): number {
  return values.BidPrice > 0 && values.AskPrice > 0 ? (values.BidPrice + values.AskPrice) / 2 : Number.NaN;
}

export function buildStrikeRows(board: TraderBoard): StrikeRow[] {
  const rowsByStrike = new Map<number, StrikeRow>();
  board.Composition.Strikes.forEach((strike, optionIndex) => {
    const row = rowsByStrike.get(strike) ?? {
      strike,
      call: null,
      put: null,
      moneyness: classifyMoneyness(strike, board.SpotPrice),
    };
    if (board.Composition.IsCall[optionIndex]) {
      row.call = sideValuesAt(board, optionIndex);
      row.callOptionId = board.Composition.OptionIds[optionIndex];
    } else {
      row.put = sideValuesAt(board, optionIndex);
      row.putOptionId = board.Composition.OptionIds[optionIndex];
    }
    rowsByStrike.set(strike, row);
  });
  return [...rowsByStrike.values()].sort((left, right) => left.strike - right.strike);
}

export function spotAgeInSeconds(board: TraderBoard, nowUnixMilliseconds: number): number {
  return Math.max(0, Math.round((nowUnixMilliseconds - board.SpotQuotedAtUnixMilliseconds) / 1000));
}

export const frozenBoardAfterMilliseconds = 60_000;

export function boardAgeInSeconds(board: TraderBoard, nowUnixMilliseconds: number): number {
  return Math.max(0, Math.round((nowUnixMilliseconds - board.ValuedAtUnixMilliseconds) / 1000));
}

export function isBoardFrozenAt(board: TraderBoard, nowUnixMilliseconds: number): boolean {
  return nowUnixMilliseconds - board.ValuedAtUnixMilliseconds > frozenBoardAfterMilliseconds;
}

export function nearestStrikeToSpot(rows: StrikeRow[], spotPrice: number): number | null {
  let nearest: number | null = null;
  for (const row of rows) {
    if (nearest === null || Math.abs(row.strike - spotPrice) < Math.abs(nearest - spotPrice)) {
      nearest = row.strike;
    }
  }
  return nearest;
}
