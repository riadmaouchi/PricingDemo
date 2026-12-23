import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export const longestParentOrderInMinutes = 7 * 24 * 60;

export const shownParentOrders = 5;

const activeStates = new Set(["Working", "Paused"]);

export function quantityStepOf(quantity: string): string {
  const decimals = quantity.split(".")[1]?.length ?? 0;
  return decimals === 0 ? "1" : `0.${"0".repeat(decimals - 1)}1`;
}

export function parentOrderDurationOf(typed: string): number | null {
  const trimmed = typed.trim();
  if (!/^\d+$/.test(trimmed)) {
    return null;
  }
  const minutes = Number(trimmed);
  return minutes >= 1 && minutes <= longestParentOrderInMinutes ? minutes : null;
}

export function parentOrdersShownOf(orders: readonly ParentOrderMessage[]): ParentOrderMessage[] {
  const active = orders.filter((order) => activeStates.has(order.State));
  const over = orders.filter((order) => !activeStates.has(order.State));
  return [...active, ...over].slice(0, shownParentOrders);
}

export function doneShareOf(order: ParentOrderMessage): number {
  const quantity = Number(order.Quantity);
  return quantity > 0 ? Math.min(1, Number(order.QuantityDone) / quantity) : 0;
}
