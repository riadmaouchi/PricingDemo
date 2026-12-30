import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { amountOf, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { clientLabelOf, inboxOrder } from "@pricing/desk-kit/quotes/requestInbox";

export const openRequestOrders = ["urgency", "size", "client"] as const;
export type OpenRequestOrder = (typeof openRequestOrders)[number];

export const openRequestOrderKey = "pricing-desk.open-request-order";

export function notionalOf(stream: QuoteStreamMessage): number {
  const contracts = amountOf(stream.Quantity);
  return stream.Legs.reduce(
    (sum, leg) => sum + unitsOf(stream.UnderlyingSymbol, contracts * leg.Ratio) * amountOf(leg.Strike),
    0,
  );
}

export function openRequestsIn(order: OpenRequestOrder, streams: readonly QuoteStreamMessage[]): QuoteStreamMessage[] {
  const mostUrgentFirst = inboxOrder(streams);
  switch (order) {
    case "size":
      return mostUrgentFirst.sort((left, right) => notionalOf(right) - notionalOf(left));
    case "client":
      return mostUrgentFirst.sort((left, right) => clientLabelOf(left).localeCompare(clientLabelOf(right)));
    default:
      return mostUrgentFirst;
  }
}

export function savedOpenRequestOrder(): OpenRequestOrder {
  try {
    const saved = window.localStorage.getItem(openRequestOrderKey);
    return openRequestOrders.find((order) => order === saved) ?? "urgency";
  } catch {
    return "urgency";
  }
}

export function saveOpenRequestOrder(order: OpenRequestOrder) {
  try {
    window.localStorage.setItem(openRequestOrderKey, order);
  } catch {
    return;
  }
}
