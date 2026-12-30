import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import type { HedgeResultMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { explainedParts } from "./bookRisk";
import { type DeskPosition, profitAndLossExplainOf, type ValuationPoint, valuationPointOf } from "./positionMarks";
import type { ChainOfTheBook } from "./useChainsOfTheBook";

export const resultParts = [...explainedParts, "trades", "hedges"] as const;

export type ChainValuations = Record<string, ValuationPoint>;

export type ResultReference = {
  takenAt: number;
  dayStart: number;
  positions: DeskPosition[];
  chains: ChainValuations;
  hedges: number | null;
};

export type ResultSinceReference = Record<(typeof resultParts)[number] | "total", number> & {
  areHedgesKnown: boolean;
  optionsNotMeasured: number;
};

export const resultReferenceKeyOf = (underlyingSymbol: string) => `pricing-desk.result-reference.${underlyingSymbol}`;

export function hedgeResultOf(message: HedgeResultMessage | null, underlyingSymbol: string): number | null {
  if (!message?.Underlyings) {
    return null;
  }
  const line = message.Underlyings.find((underlying) => underlying.UnderlyingSymbol === underlyingSymbol);
  if (!line) {
    return 0;
  }
  return line.Result === null ? null : Number(line.Result);
}

export function valuationsOfTheBook(chains: readonly ChainOfTheBook[]): ChainValuations {
  return Object.fromEntries(
    chains.map(({ expiryDate, board, positions }) => {
      const point = valuationPointOf(board);
      const held = new Set(positions.map((position) => position.optionId));
      const options = Object.fromEntries(Object.entries(point.options).filter(([optionId]) => held.has(optionId)));
      return [expiryDate, { ...point, options }];
    }),
  );
}

function bookedResultOf(position: DeskPosition | undefined, chains: ChainValuations): number {
  if (!position) {
    return 0;
  }
  if (position.netQuantity === 0) {
    return position.realizedProfitAndLoss;
  }
  const fair = chains[position.expiryDate]?.options[position.optionId]?.deskFair ?? Number.NaN;
  const units = unitsOf(position.underlyingSymbol, position.netQuantity);
  return position.realizedProfitAndLoss + units * (fair - position.averageOpenPrice);
}

export function resultSinceReferenceOf(
  reference: ResultReference,
  positions: readonly DeskPosition[],
  chains: ChainValuations,
  hedges: number | null,
): ResultSinceReference {
  const hedgesSince = hedges === null || reference.hedges === null ? null : hedges - reference.hedges;
  const result: ResultSinceReference = {
    delta: 0,
    gamma: 0,
    vega: 0,
    theta: 0,
    marks: 0,
    unexplained: 0,
    trades: 0,
    hedges: hedgesSince ?? 0,
    total: 0,
    areHedgesKnown: hedgesSince !== null,
    optionsNotMeasured: 0,
  };
  const heldBefore = new Map(reference.positions.map((position) => [position.optionId, position]));
  for (const position of positions) {
    const before = heldBefore.get(position.optionId);
    const change = bookedResultOf(position, chains) - bookedResultOf(before, reference.chains);
    if (!Number.isFinite(change)) {
      result.optionsNotMeasured += 1;
      continue;
    }
    const valuedBefore = reference.chains[position.expiryDate];
    const valuedNow = chains[position.expiryDate];
    const held = before && valuedBefore && valuedNow ? profitAndLossExplainOf([before], valuedBefore, valuedNow) : null;
    for (const part of explainedParts) {
      result[part] += held?.[part] ?? 0;
    }
    result.trades += change - (held?.total ?? 0);
    result.total += change;
  }
  result.total += result.hedges;
  return result;
}

function isResultReference(stored: unknown): stored is ResultReference {
  if (typeof stored !== "object" || stored === null) {
    return false;
  }
  const { takenAt, dayStart, positions, chains, hedges } = stored as Partial<ResultReference>;
  return (
    typeof takenAt === "number" &&
    typeof dayStart === "number" &&
    Array.isArray(positions) &&
    typeof chains === "object" &&
    chains !== null &&
    (hedges === null || typeof hedges === "number")
  );
}

export function readResultReference(text: string | null, dayStart: number): ResultReference | null {
  try {
    const stored: unknown = JSON.parse(text ?? "null");
    return isResultReference(stored) && stored.dayStart === dayStart ? stored : null;
  } catch {
    return null;
  }
}
