import type {
  DeskHedgeMessage,
  HedgeChildOrderMessage,
  HedgeRoutingMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";

export type RoutedHedge = DeskHedgeMessage & { Routing: HedgeRoutingMessage };

export type RoutingFigures = { sent: number; resent: number; refused: number; saved: number | null };

export function routedHedgesOf(hedges: readonly DeskHedgeMessage[] | null): RoutedHedge[] {
  return (hedges ?? []).filter((hedge): hedge is RoutedHedge => (hedge.Routing?.Orders.length ?? 0) > 0);
}

export function isResent(order: HedgeChildOrderMessage, routing: HedgeRoutingMessage): boolean {
  return order.SentAtUnixMilliseconds > Math.min(...routing.Orders.map((other) => other.SentAtUnixMilliseconds));
}

export function routingFiguresOf(hedges: readonly RoutedHedge[]): RoutingFigures {
  const orders = hedges.flatMap(({ Routing }) => Routing.Orders.map((order) => ({ order, routing: Routing })));
  const compared = hedges.filter(({ Routing }) => Routing.SavedAgainstBestVenue !== null);
  return {
    sent: orders.length,
    resent: orders.filter(({ order, routing }) => isResent(order, routing)).length,
    refused: orders.filter(({ order }) => order.State === "Rejected").length,
    saved:
      compared.length > 0
        ? compared.reduce((total, { Routing }) => total + Number(Routing.SavedAgainstBestVenue), 0)
        : null,
  };
}

const childOrderStates = ["Sent", "Unanswered", "Filled", "PartiallyFilled", "Rejected"] as const;

export type ChildOrderState = (typeof childOrderStates)[number];

export function childOrderStateOf(state: string): ChildOrderState {
  return childOrderStates.find((known) => known === state) ?? "Sent";
}
