import { priceDecimalsOf } from "@pricing/desk-kit/chains/chainPrecision";
import type { ScaleRange } from "./scaleOfPrices";

export type HandleSide = "bid" | "ask";

export type HandlePrices = { bid: number | null; ask: number | null };

export const ticksPerShiftedStep = 5;

const roundedToTick = (price: number, tick: number) =>
  Number((Math.round(price / tick) * tick).toFixed(priceDecimalsOf(tick)));

export function handlePriceWithin(side: HandleSide, price: number, tick: number, prices: HandlePrices): number {
  const snapped = Math.max(tick, roundedToTick(price, tick));
  if (side === "bid" && prices.ask !== null) {
    return Math.min(snapped, roundedToTick(prices.ask - tick, tick));
  }
  if (side === "ask" && prices.bid !== null) {
    return Math.max(snapped, roundedToTick(prices.bid + tick, tick));
  }
  return snapped;
}

export function handleMovedBy(side: HandleSide, steps: number, tick: number, prices: HandlePrices): HandlePrices {
  const current = prices[side];
  if (current === null) {
    return prices;
  }
  return { ...prices, [side]: handlePriceWithin(side, current + steps * tick, tick, prices) };
}

export function stepsOfKey(key: string, isShifted: boolean): number {
  const size = isShifted ? ticksPerShiftedStep : 1;
  if (key === "ArrowRight" || key === "ArrowUp") {
    return size;
  }
  if (key === "ArrowLeft" || key === "ArrowDown") {
    return -size;
  }
  return 0;
}

export function priceAtPosition(share: number, fair: number, tick: number, range: ScaleRange): number {
  const bounded = Math.min(1, Math.max(0, share));
  return fair + (range.lowestTicks + bounded * range.spanInTicks) * tick;
}

export function priceToWire(price: number | null, tick: number): string | null {
  return price === null ? null : price.toFixed(priceDecimalsOf(tick));
}

export function isSameHandlePrices(left: HandlePrices, right: HandlePrices): boolean {
  return left.bid === right.bid && left.ask === right.ask;
}
