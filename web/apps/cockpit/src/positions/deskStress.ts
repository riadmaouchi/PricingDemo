import type { DeskStressMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export type StressMove = { spotMoveInPercent: number; volatilityMoveInPoints: number; profitAndLoss: number };

export type StressRow = { volatilityMoveInPoints: number; moves: StressMove[] };

export type StressScope = { rows: StressRow[]; worst: StressMove | null };

export type EstimatedChain = { underlyingSymbol: string; expiryDate: string | null };

const heldWithoutExpiry = "9999-12-31";

export function stressScopeOf(stress: DeskStressMessage, underlyingSymbol: string | null): StressScope {
  const held = stress.Underlyings.find((underlying) => underlying.UnderlyingSymbol === underlyingSymbol);
  const profitAndLoss = held?.ProfitAndLoss ?? stress.DeskProfitAndLoss;
  const worstMove = held ? held.WorstMove : stress.WorstMove;
  const width = stress.SpotMovesInPercent.length;
  const rows = stress.VolatilityMovesInPoints.map((volatilityMoveInPoints, row) => ({
    volatilityMoveInPoints,
    moves: stress.SpotMovesInPercent.map((spotMoveInPercent, column) => ({
      spotMoveInPercent,
      volatilityMoveInPoints,
      profitAndLoss: profitAndLoss[row * width + column] ?? Number.NaN,
    })),
  }));
  return { rows, worst: worstMove === null ? null : (rows.flatMap((row) => row.moves)[worstMove] ?? null) };
}

export function estimatedChainsOf(stress: DeskStressMessage, underlyingSymbol: string | null): EstimatedChain[] {
  return stress.Underlyings.filter(
    (underlying) => underlyingSymbol === null || underlying.UnderlyingSymbol === underlyingSymbol,
  ).flatMap((underlying) =>
    underlying.EstimatedExpiries.map((expiryDate) => ({
      underlyingSymbol: underlying.UnderlyingSymbol,
      expiryDate: expiryDate === heldWithoutExpiry ? null : expiryDate,
    })),
  );
}
