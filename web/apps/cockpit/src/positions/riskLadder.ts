import type { DeskGreeks } from "./positionMarks";
import { gridSpotMovesInPercent, scenarioProfitAndLossOf } from "./whatIfScenario";

export type ChainRisk = { expiryDate: string; spot: number; greeks: DeskGreeks };

export type BookLadderRow = { spotMovePercent: number; byExpiry: number[]; total: number };

export type BookLadder = {
  expiries: string[];
  delta: number[];
  vegaPerPoint: number[];
  thetaPerDay: number[];
  totalDelta: number;
  totalVegaPerPoint: number;
  totalThetaPerDay: number;
  rows: BookLadderRow[];
};

const sum = (values: readonly number[]) => values.reduce((total, value) => total + value, 0);

export function bookLadderOf(chains: readonly ChainRisk[], volatilityMovePoints = 0): BookLadder {
  const held = chains
    .filter((chain) => chain.greeks.positionsOnTheChain > 0 && chain.spot > 0)
    .toSorted((left, right) => left.expiryDate.localeCompare(right.expiryDate));
  const rows = gridSpotMovesInPercent.map((spotMovePercent) => {
    const byExpiry = held.map(
      (chain) =>
        scenarioProfitAndLossOf(chain.greeks, chain.spot, { spotMovePercent, volatilityMovePoints, daysAhead: 0 })
          .total,
    );
    return { spotMovePercent, byExpiry, total: sum(byExpiry) };
  });
  const delta = held.map((chain) => chain.greeks.delta);
  const vegaPerPoint = held.map((chain) => chain.greeks.vega);
  const thetaPerDay = held.map((chain) => chain.greeks.theta);
  return {
    expiries: held.map((chain) => chain.expiryDate),
    delta,
    vegaPerPoint,
    thetaPerDay,
    totalDelta: sum(delta),
    totalVegaPerPoint: sum(vegaPerPoint),
    totalThetaPerDay: sum(thetaPerDay),
    rows,
  };
}
