import { isStillTrading } from "../chains/expiryCalendar";
import { measureOf, type TraderBoard } from "../chains/traderBoard";

export type DeskPosition = {
  optionId: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: "Call" | "Put";
  netQuantity: number;
  averageOpenPrice: number;
  realizedProfitAndLoss: number;
  tradeCount: number;
  lastTradedAt: string | null;
};

export function deskPositionsPath(underlyingSymbol?: string): string {
  return underlyingSymbol
    ? `/api/positions/?${new URLSearchParams({ underlyingSymbol }).toString()}`
    : "/api/positions/";
}

export function theoreticalValueOf(board: TraderBoard | null, optionId: string): number {
  if (!board) {
    return Number.NaN;
  }
  const index = board.Composition.OptionIds.indexOf(optionId);
  return index < 0 ? Number.NaN : (measureOf(board, "TheoreticalValue")[index] ?? Number.NaN);
}

export function unrealizedProfitAndLossOf(position: DeskPosition, markPrice: number): number {
  return Number.isFinite(markPrice) ? position.netQuantity * (markPrice - position.averageOpenPrice) : Number.NaN;
}

export function isExpiredPosition(position: DeskPosition, nowUnixMilliseconds: number): boolean {
  return !isStillTrading(position.expiryDate, nowUnixMilliseconds);
}

function rankOf(position: DeskPosition, nowUnixMilliseconds: number): number {
  if (position.netQuantity === 0) {
    return 2;
  }
  return isExpiredPosition(position, nowUnixMilliseconds) ? 1 : 0;
}

export function openPositionsFirst(positions: readonly DeskPosition[], nowUnixMilliseconds: number): DeskPosition[] {
  return [...positions].sort(
    (left, right) =>
      rankOf(left, nowUnixMilliseconds) - rankOf(right, nowUnixMilliseconds) ||
      left.expiryDate.localeCompare(right.expiryDate) ||
      left.underlyingSymbol.localeCompare(right.underlyingSymbol) ||
      left.strike - right.strike,
  );
}

export type DeskGreeks = { delta: number; gamma: number; vega: number; theta: number; positionsOnTheChain: number };

const vegaPerVolatilityPoint = 1 / 100;
const thetaPerDay = 1 / 365;

export function deskGreeksOf(positions: readonly DeskPosition[], board: TraderBoard | null): DeskGreeks {
  const greeks: DeskGreeks = { delta: 0, gamma: 0, vega: 0, theta: 0, positionsOnTheChain: 0 };
  if (!board) {
    return greeks;
  }
  const [delta, gamma, vega, theta] = (["Delta", "Gamma", "Vega", "Theta"] as const).map((measure) =>
    measureOf(board, measure),
  );
  for (const position of positions) {
    const index = board.Composition.OptionIds.indexOf(position.optionId);
    if (index < 0 || position.netQuantity === 0) {
      continue;
    }
    greeks.positionsOnTheChain += 1;
    greeks.delta += position.netQuantity * (delta?.[index] ?? Number.NaN);
    greeks.gamma += position.netQuantity * (gamma?.[index] ?? Number.NaN);
    greeks.vega += position.netQuantity * (vega?.[index] ?? Number.NaN) * vegaPerVolatilityPoint;
    greeks.theta += position.netQuantity * (theta?.[index] ?? Number.NaN) * thetaPerDay;
  }
  return greeks;
}

export type PositionSections = { open: DeskPosition[]; expired: DeskPosition[]; flat: DeskPosition[] };

export function positionSectionsOf(positions: readonly DeskPosition[], nowUnixMilliseconds: number): PositionSections {
  const ordered = openPositionsFirst(positions, nowUnixMilliseconds);
  return {
    open: ordered.filter((position) => position.netQuantity !== 0 && !isExpiredPosition(position, nowUnixMilliseconds)),
    expired: ordered.filter(
      (position) => position.netQuantity !== 0 && isExpiredPosition(position, nowUnixMilliseconds),
    ),
    flat: ordered.filter((position) => position.netQuantity === 0),
  };
}

export type PositionGroup = { underlyingSymbol: string; expiryDate: string; positions: DeskPosition[] };

export function groupedByChain(positions: readonly DeskPosition[]): PositionGroup[] {
  const groups: PositionGroup[] = [];
  for (const position of positions) {
    const last = groups.at(-1);
    if (last && last.underlyingSymbol === position.underlyingSymbol && last.expiryDate === position.expiryDate) {
      last.positions.push(position);
    } else {
      groups.push({
        underlyingSymbol: position.underlyingSymbol,
        expiryDate: position.expiryDate,
        positions: [position],
      });
    }
  }
  return groups;
}
