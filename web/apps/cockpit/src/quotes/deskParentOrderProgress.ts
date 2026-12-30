import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export type ParentOrderAction = "Pause" | "Resume" | "Stop";

export const parentOrderActions: readonly ParentOrderAction[] = ["Pause", "Resume", "Stop"];

export const shownDeskParentOrders = 8;

const activeStates = new Set(["Working", "Paused"]);

export const isWorkedForAClient = (order: ParentOrderMessage) => activeStates.has(order.State);

export function deskParentOrdersShownOf(orders: readonly ParentOrderMessage[]): ParentOrderMessage[] {
  const active = orders.filter(isWorkedForAClient);
  const over = orders.filter((order) => !isWorkedForAClient(order));
  return [...active, ...over].slice(0, shownDeskParentOrders);
}

export function doneShareOf(order: ParentOrderMessage): number {
  const quantity = Number(order.Quantity);
  return quantity > 0 ? Math.min(1, Number(order.QuantityDone) / quantity) : 0;
}

export function allowsParentOrder(order: ParentOrderMessage, action: ParentOrderAction): boolean {
  return order.Actions.includes(action);
}
