import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import { measureOf } from "@pricing/desk-kit/chains/traderBoard";
import type { ChainOfTheBook } from "./useChainsOfTheBook";

export const bookGreeks = ["gamma", "vega", "delta", "theta"] as const;
export type BookGreek = (typeof bookGreeks)[number];

export type HeldOption = {
  expiryDate: string;
  strike: number;
  right: "Call" | "Put";
  contracts: number;
  units: number;
  greeks: Record<BookGreek, number>;
  volatility: number;
  forward: number;
  spot: number;
  yearsLeft: number;
};

const onePercent = 1 / 100;
const oneVolatilityPoint = 1 / 100;
const oneDay = 1 / 365;
const millisecondsPerYear = 365 * 24 * 60 * 60 * 1_000;

const sum = (values: readonly number[]) => values.reduce((total, value) => total + value, 0);

export function heldOptionsOf(chains: readonly ChainOfTheBook[], now: number): HeldOption[] {
  return chains.flatMap(({ board, expiryDate, positions }) =>
    positions.flatMap((position) => {
      const index = board.Composition.OptionIds.indexOf(position.optionId);
      const measured = (measure: Parameters<typeof measureOf>[1]) => measureOf(board, measure)[index] ?? Number.NaN;
      const units = unitsOf(position.underlyingSymbol, position.netQuantity);
      const greeks = {
        gamma: units * measured("Gamma") * board.SpotPrice * onePercent,
        vega: units * measured("Vega") * oneVolatilityPoint,
        delta: units * measured("Delta"),
        theta: units * measured("Theta") * oneDay,
      };
      return Object.values(greeks).every(Number.isFinite)
        ? [
            {
              expiryDate,
              strike: position.strike,
              right: position.right,
              contracts: position.netQuantity,
              units,
              greeks,
              volatility: measured("ModelVolatility"),
              forward: board.Forward,
              spot: board.SpotPrice,
              yearsLeft: (expiresAt(position.underlyingSymbol, expiryDate) - now) / millisecondsPerYear,
            },
          ]
        : [];
    }),
  );
}

export type GreekCell = { value: number; calls: number; puts: number };

export type GreekMap = {
  expiries: string[];
  rows: { strike: number; cells: (GreekCell | null)[]; total: number }[];
  totals: number[];
  total: number;
  largest: number;
};

const contractsOf = (options: readonly HeldOption[], right: HeldOption["right"]) =>
  sum(options.filter((option) => option.right === right).map((option) => option.contracts));

const distinctSorted = <T extends string | number>(values: readonly T[], order: (left: T, right: T) => number) =>
  [...new Set(values)].sort(order);

export function greekMapOf(options: readonly HeldOption[], greek: BookGreek): GreekMap {
  const expiries = distinctSorted(
    options.map((option) => option.expiryDate),
    (left, right) => left.localeCompare(right),
  );
  const strikes = distinctSorted(
    options.map((option) => option.strike),
    (left, right) => left - right,
  );
  const greekOf = (held: readonly HeldOption[]) => sum(held.map((option) => option.greeks[greek]));
  const rows = strikes.map((strike) => {
    const atTheStrike = options.filter((option) => option.strike === strike);
    return {
      strike,
      cells: expiries.map((expiryDate) => {
        const held = atTheStrike.filter((option) => option.expiryDate === expiryDate);
        return held.length === 0
          ? null
          : { value: greekOf(held), calls: contractsOf(held, "Call"), puts: contractsOf(held, "Put") };
      }),
      total: greekOf(atTheStrike),
    };
  });
  return {
    expiries,
    rows,
    totals: expiries.map((expiryDate) => greekOf(options.filter((option) => option.expiryDate === expiryDate))),
    total: greekOf(options),
    largest: Math.max(0, ...rows.flatMap((row) => row.cells.map((cell) => Math.abs(cell?.value ?? 0)))),
  };
}

export type GreekSource = { expiryDate: string; strike: number; value: number; share: number };

export function mainSourcesOf(map: GreekMap, most = 3): GreekSource[] {
  const cells = map.rows.flatMap((row) =>
    row.cells.flatMap((cell, index) => {
      const expiryDate = map.expiries[index];
      return cell && cell.value !== 0 && expiryDate ? [{ expiryDate, strike: row.strike, value: cell.value }] : [];
    }),
  );
  const gross = sum(cells.map((cell) => Math.abs(cell.value)));
  return cells
    .map((cell) => ({ ...cell, share: Math.abs(cell.value) / gross }))
    .toSorted((left, right) => right.share - left.share)
    .slice(0, most);
}

export const gammaSpotMovesInPercent = [-10, -7, -5, -2, 0, 2, 5, 7, 10] as const;

export type GammaLevel = { spotMovePercent: number; spot: number; gamma: number };

function deltaChangeForOnePercentAt(option: HeldOption, spot: number): number {
  const deviation = option.volatility * Math.sqrt(option.yearsLeft);
  if (Number.isNaN(deviation) || deviation <= 0) {
    return 0;
  }
  const forward = (option.forward * spot) / option.spot;
  const distance = Math.log(forward / option.strike) / deviation + deviation / 2;
  const density = Math.exp(-(distance * distance) / 2) / Math.sqrt(2 * Math.PI);
  return (option.units * density * onePercent) / deviation;
}

export function gammaAlongTheSpotOf(options: readonly HeldOption[]): GammaLevel[] {
  const spot = options[0]?.spot ?? 0;
  return gammaSpotMovesInPercent.map((spotMovePercent) => {
    const level = spot * (1 + spotMovePercent / 100);
    return {
      spotMovePercent,
      spot: level,
      gamma: sum(options.map((option) => deltaChangeForOnePercentAt(option, level))),
    };
  });
}

export type GammaDanger = GammaLevel & { expiryDate: string; dollarsToHedge: number };

export function gammaDangerOf(options: readonly HeldOption[]): GammaDanger | null {
  const [worst] = gammaAlongTheSpotOf(options).toSorted(
    (left, right) => left.gamma * left.spot - right.gamma * right.spot,
  );
  if (!worst || worst.gamma >= 0) {
    return null;
  }
  const [expiry] = distinctSorted(
    options.map((option) => option.expiryDate),
    (left, right) => left.localeCompare(right),
  )
    .map((expiryDate) => ({
      expiryDate,
      gamma: sum(
        options
          .filter((option) => option.expiryDate === expiryDate)
          .map((option) => deltaChangeForOnePercentAt(option, worst.spot)),
      ),
    }))
    .toSorted((left, right) => left.gamma - right.gamma);
  return expiry
    ? { ...worst, expiryDate: expiry.expiryDate, dollarsToHedge: Math.abs(worst.gamma) * worst.spot }
    : null;
}
