import { type PayoffMarket, volatilityAt } from "@pricing/desk-kit/quotes/payoffAhead";

export type PriceScale = { lowest: number; highest: number; step: number };

export type ConePoint = { share: number; low: number; high: number };

const farthestDeviations = 2.5;
const stepsOnTheScale = 80;
const conePoints = 24;

export function deviationOf(market: PayoffMarket): number {
  return volatilityAt(market, market.forward) * Math.sqrt(market.yearsToExpiry);
}

function priceAt(market: PayoffMarket, share: number, deviations: number): number {
  const deviation = deviationOf(market) * Math.sqrt(share);
  const drift = Math.log(market.forward / market.spot) * share;
  return market.spot * Math.exp(drift - deviation ** 2 / 2 + deviations * deviation);
}

export function coneOf(market: PayoffMarket): ConePoint[] {
  return Array.from({ length: conePoints + 1 }, (_, index) => {
    const share = index / conePoints;
    return { share, low: priceAt(market, share, -1), high: priceAt(market, share, 1) };
  });
}

export function roundStepOf(span: number): number {
  const power = 10 ** Math.floor(Math.log10(span));
  const leading = [1, 2, 5].find((digit) => digit * power >= span) ?? 10;
  return leading * power;
}

export function priceScaleOf(market: PayoffMarket, history: readonly number[]): PriceScale {
  const lowest = Math.min(priceAt(market, 1, -farthestDeviations), ...history);
  const highest = Math.max(priceAt(market, 1, farthestDeviations), ...history);
  const step = roundStepOf((highest - lowest) / stepsOnTheScale);
  return { lowest: Math.floor(lowest / step) * step, highest: Math.ceil(highest / step) * step, step };
}

export function onTheScale(price: number, { lowest, highest, step }: PriceScale): number {
  const stepped = Math.round(price / step) * step;
  return Number(Math.min(highest, Math.max(lowest, stepped)).toPrecision(12));
}
