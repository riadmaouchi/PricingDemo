import { amountOf, type DeskQuotingMessage, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

import { isWorked } from "./hedgeOrderProgress";

export type TradeDelta = { traded: number; leftToHedge: number };

export function unitsStillWorkedOn(underlyingSymbol: string, orders: readonly HedgeOrderMessage[]): number {
  return orders
    .filter((order) => order.UnderlyingSymbol === underlyingSymbol && isWorked(order))
    .reduce((units, order) => {
      const left = Number(order.Units) - Number(order.Filled);
      return units + (order.Side === "Buy" ? left : -left);
    }, 0);
}

export function tradeDeltaOf(
  stream: QuoteStreamMessage,
  desk: DeskQuotingMessage,
  dollarsStillWorkedOn = 0,
): TradeDelta | null {
  if (stream.TradeSide === null || stream.DeskPricing === null || stream.DeltaHedge !== null) {
    return null;
  }
  const deltaIfBought = amountOf(stream.DeskPricing.DeskDollarDeltaIfClientBuys);
  const traded = stream.TradeSide === "Buy" ? deltaIfBought : -deltaIfBought;
  const held =
    amountOf(desk.Exposure.find((line) => line.UnderlyingSymbol === stream.UnderlyingSymbol)?.DollarDelta ?? "0") +
    dollarsStillWorkedOn;
  const isStillHeld = Math.sign(held) === Math.sign(traded);
  return { traded, leftToHedge: isStillHeld ? Math.sign(traded) * Math.min(Math.abs(traded), Math.abs(held)) : 0 };
}
