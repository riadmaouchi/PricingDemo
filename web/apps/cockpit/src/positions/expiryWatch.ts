import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import type { HeldOption } from "./greeksByStrike";
import type { DeskPosition } from "./positionMarks";

export const nearExpiryHorizonInDays = 2;
const millisecondsPerDay = 86_400_000;
const hoursPerYear = 365 * 24;
const movesWatched = 2;

const sum = (values: readonly number[]) => values.reduce((total, value) => total + value, 0);

export type SplitPositions = { near: DeskPosition[]; nextExpiry: string | null };

export function nearExpiryPositionsOf(
  underlyingSymbol: string,
  positions: readonly DeskPosition[],
  now: number,
): SplitPositions {
  const open = positions.filter(
    (position) =>
      position.underlyingSymbol === underlyingSymbol &&
      position.netQuantity !== 0 &&
      expiresAt(underlyingSymbol, position.expiryDate) > now,
  );
  const isNear = (position: DeskPosition) =>
    expiresAt(underlyingSymbol, position.expiryDate) - now <= nearExpiryHorizonInDays * millisecondsPerDay;
  const [nextExpiry] = open.map((position) => position.expiryDate).toSorted((left, right) => left.localeCompare(right));
  return { near: open.filter(isNear), nextExpiry: nextExpiry ?? null };
}

export type StrikeAtRisk = {
  strike: number;
  calls: number;
  puts: number;
  distance: number;
  isWithinOneMove: boolean;
  deltaWhenCrossedUpwards: number;
};

export type Ending = { moves: -1 | 0 | 1; spot: number; deliveredDelta: number; toTradeBefore: number };

export type NearExpiry = {
  expiryDate: string;
  hoursLeft: number;
  spot: number;
  expectedMove: number;
  delta: number;
  strikes: StrikeAtRisk[];
  endings: Ending[];
};

function deliveredDeltaOf(option: HeldOption, spot: number): number {
  if (option.right === "Call") {
    return spot > option.strike ? option.units : 0;
  }
  return spot < option.strike ? -option.units : 0;
}

function expectedMoveOf(options: readonly HeldOption[]): number {
  const [nearestTheMoney] = options.toSorted(
    (left, right) => Math.abs(left.strike - left.spot) - Math.abs(right.strike - right.spot),
  );
  return nearestTheMoney
    ? nearestTheMoney.spot * nearestTheMoney.volatility * Math.sqrt(Math.max(0, nearestTheMoney.yearsLeft))
    : 0;
}

function strikesAtRiskOf(options: readonly HeldOption[], spot: number, expectedMove: number): StrikeAtRisk[] {
  const contractsOf = (held: readonly HeldOption[], right: HeldOption["right"]) =>
    sum(held.filter((option) => option.right === right).map((option) => option.contracts));
  return [...new Set(options.map((option) => option.strike))]
    .filter((strike) => Math.abs(strike - spot) <= movesWatched * expectedMove)
    .toSorted((left, right) => left - right)
    .map((strike) => {
      const held = options.filter((option) => option.strike === strike);
      return {
        strike,
        calls: contractsOf(held, "Call"),
        puts: contractsOf(held, "Put"),
        distance: strike / spot - 1,
        isWithinOneMove: Math.abs(strike - spot) <= expectedMove,
        deltaWhenCrossedUpwards: sum(held.map((option) => option.units)),
      };
    });
}

function nearExpiryOf(expiryDate: string, options: readonly HeldOption[]): NearExpiry {
  const spot = options[0]?.spot ?? 0;
  const expectedMove = expectedMoveOf(options);
  const delta = sum(options.map((option) => option.greeks.delta));
  return {
    expiryDate,
    hoursLeft: (options[0]?.yearsLeft ?? 0) * hoursPerYear,
    spot,
    expectedMove,
    delta,
    strikes: strikesAtRiskOf(options, spot, expectedMove),
    endings: ([-1, 0, 1] as const).map((moves) => {
      const level = spot + moves * expectedMove;
      const deliveredDelta = sum(options.map((option) => deliveredDeltaOf(option, level)));
      return { moves, spot: level, deliveredDelta, toTradeBefore: delta - deliveredDelta };
    }),
  };
}

export function nearExpiriesOf(options: readonly HeldOption[]): NearExpiry[] {
  return [...new Set(options.map((option) => option.expiryDate))]
    .toSorted((left, right) => left.localeCompare(right))
    .map((expiryDate) =>
      nearExpiryOf(
        expiryDate,
        options.filter((option) => option.expiryDate === expiryDate),
      ),
    );
}
