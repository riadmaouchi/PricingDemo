import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export type HedgeOrderAction = "Pause" | "Resume" | "Cancel";

export const hedgeOrderActions: readonly HedgeOrderAction[] = ["Pause", "Resume", "Cancel"];

export const shownHedgeOrders = 5;

export const longestHedgeOrderInMinutes = 24 * 60;

export const usualHedgeDurationInMinutes = 30;

export const highestParticipationInPercent = 50;

const activeStates = new Set(["Working", "Paused"]);

export const isWorked = (order: HedgeOrderMessage) => activeStates.has(order.State);

export function hedgeOrdersShownOf(orders: readonly HedgeOrderMessage[]): HedgeOrderMessage[] {
  const active = orders.filter(isWorked);
  const over = orders.filter((order) => !isWorked(order));
  return [...active, ...over].slice(0, shownHedgeOrders);
}

export function filledShareOf(order: HedgeOrderMessage): number {
  const units = Number(order.Units);
  return units > 0 ? Math.min(1, Number(order.Filled) / units) : 0;
}

export function slippageInBasisPointsOf(order: HedgeOrderMessage): number | null {
  if (order.AveragePrice === null || order.TimeWeightedPrice === null) {
    return null;
  }
  const average = Number(order.AveragePrice);
  const benchmark = Number(order.TimeWeightedPrice);
  if (!(benchmark > 0)) {
    return null;
  }
  const paidAboveTheBenchmark = (average - benchmark) / benchmark;
  return Math.round((order.Side === "Buy" ? paidAboveTheBenchmark : -paidAboveTheBenchmark) * 10_000 * 10) / 10;
}

export function allowsHedgeOrder(order: HedgeOrderMessage, action: HedgeOrderAction): boolean {
  return order.Actions.includes(action);
}

export function hedgeDurationOf(typed: string): number | null {
  const trimmed = typed.trim();
  if (!/^\d+$/.test(trimmed)) {
    return null;
  }
  const minutes = Number(trimmed);
  return minutes >= 1 && minutes <= longestHedgeOrderInMinutes ? minutes : null;
}

export function participationRateOf(typedPercent: string, language: DeskLanguage): string | null {
  const percent = amountToWire(typedPercent, language);
  if (percent === null || Number(percent) > highestParticipationInPercent) {
    return null;
  }
  const rate = Number((Number(percent) / 100).toFixed(6));
  return rate > 0 ? rate.toFixed(6).replace(/0+$/, "") : null;
}
