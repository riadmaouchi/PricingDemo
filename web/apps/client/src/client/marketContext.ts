import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";

export type MarketContext = {
  underlyingSymbol: string;
  spot: number | null;
  forward: number | null;
  volatility: number | null;
  daysToExpiry: number | null;
};

const dayInMilliseconds = 86_400_000;
const expiryHourUtc = 8;

const finitePositive = (value: number) => (Number.isFinite(value) && value > 0 ? value : null);

export function daysToExpiryOf(expiryDate: string, now: number): number | null {
  const expiry = Date.parse(`${expiryDate}T0${expiryHourUtc}:00:00Z`);
  if (Number.isNaN(expiry)) {
    return null;
  }
  return Math.max(0, Math.ceil((expiry - now) / dayInMilliseconds));
}

export function marketContextOf(board: TraderBoard, now: number): MarketContext {
  return {
    underlyingSymbol: board.UnderlyingSymbol,
    spot: finitePositive(board.SpotPrice),
    forward: finitePositive(board.Forward),
    volatility: finitePositive(board.ModelVolatility),
    daysToExpiry: daysToExpiryOf(board.ExpiryDate, now),
  };
}
