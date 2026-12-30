import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { indicativePremiumOf } from "@pricing/desk-kit/quotes/indicativePremium";
import type { PayoffLeg } from "@pricing/desk-kit/quotes/payoff";
import { gainAhead, type PayoffMarket, payoffMarketOf } from "@pricing/desk-kit/quotes/payoffAhead";
import { chainKeyOf } from "./portfolioMarks";
import type { SimulatedOption } from "./simulatedOptions";

export const spotMovesInPercent = [-15, -10, -5, 0, 5, 10, 15] as const;
const volatilityMovesInPoints = [-10, 0, 10] as const;
const aDayInYears = 1 / 365;

type Boards = ReadonlyMap<string, TraderBoard>;

type ValuedLine = { underlyingSymbol: string; valueAfter: (move: Move) => number };

type Move = { spotInPercent: number; volatilityInPoints: number; yearsAhead: number };

export type PortfolioRisk = {
  gainsBySpotMove: readonly number[];
  worstLoss: number;
  gainADayLater: number;
  marginRequired: number;
};

const unmoved: Move = { spotInPercent: 0, volatilityInPoints: 0, yearsAhead: 0 };

const legOf = (line: SimulatedOption): PayoffLeg => ({
  strike: line.strike,
  right: line.right === "Put" ? "Put" : "Call",
  ratio: Math.abs(line.netContracts),
  direction: line.netContracts > 0 ? "Buy" : "Sell",
});

function valuedOn(line: SimulatedOption, market: PayoffMarket): ValuedLine {
  const units = unitsOf(line.underlyingSymbol, 1);
  return {
    underlyingSymbol: line.underlyingSymbol,
    valueAfter: (move) =>
      gainAhead([legOf(line)], 0, units, market, {
        spot: market.spot * (1 + move.spotInPercent / 100),
        yearsAhead: move.yearsAhead,
        volatilityShift: move.volatilityInPoints / 100,
      }),
  };
}

const totalAfter = (lines: readonly ValuedLine[], move: Move) =>
  lines.reduce((total, line) => total + line.valueAfter(move), 0);

const moves: readonly Move[] = spotMovesInPercent.flatMap((spotInPercent) =>
  volatilityMovesInPoints.map((volatilityInPoints) => ({ spotInPercent, volatilityInPoints, yearsAhead: 0 })),
);

function marginOf(lines: readonly ValuedLine[]): number {
  const underlyings = [...new Set(lines.map((line) => line.underlyingSymbol))];
  return underlyings.reduce((margin, underlying) => {
    const covering = lines.filter((line) => line.underlyingSymbol === underlying);
    return margin + Math.max(0, -Math.min(...moves.map((move) => totalAfter(covering, move))));
  }, 0);
}

export function portfolioRiskOf(
  lines: readonly SimulatedOption[],
  boards: Boards,
  nowUnixMilliseconds: number,
): PortfolioRisk | null {
  const valued: ValuedLine[] = [];
  for (const line of lines) {
    const board = boards.get(chainKeyOf(line));
    const market = board ? payoffMarketOf(board, nowUnixMilliseconds) : null;
    if (market === null) {
      return null;
    }
    valued.push(valuedOn(line, market));
  }
  const today = totalAfter(valued, unmoved);
  const gainAfter = (move: Move) => totalAfter(valued, move) - today;
  return {
    gainsBySpotMove: spotMovesInPercent.map((spotInPercent) => gainAfter({ ...unmoved, spotInPercent })),
    worstLoss: Math.min(0, ...moves.map(gainAfter)),
    gainADayLater: gainAfter({ ...unmoved, yearsAhead: aDayInYears }),
    marginRequired: marginOf(valued),
  };
}

export function costOf(line: SimulatedOption, boards: Boards): number | null {
  const board = boards.get(chainKeyOf(line));
  const premium = board ? indicativePremiumOf([legOf(line)], board) : null;
  return premium === null ? null : premium * unitsOf(line.underlyingSymbol, 1);
}
