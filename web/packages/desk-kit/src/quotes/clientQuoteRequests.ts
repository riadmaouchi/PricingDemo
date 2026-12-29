import { createContext, useContext } from "react";
import type { ParentOrderMessage } from "../wire/deskWire.generated";
import type { DeskQuoteRequests } from "./deskQuoteRequests";
import { type QuoteRequestHub, type StopWatching, sharedQuoteRequestHub } from "./quoteRequestHub";
import type { ClientSide, QuoteAcceptanceMessage, QuotedOptionRequest, QuoteStreamMessage } from "./quoteStreams";
import type { StrategyLegRequest } from "./strategies";

export interface ClientQuoteRequests {
  requestStream(option: QuotedOptionRequest, quantity: string, hedgesDelta?: boolean): Promise<QuoteStreamMessage>;
  requestStrategy(
    strategyName: string,
    option: QuotedOptionRequest,
    legs: StrategyLegRequest[],
    quantity: string,
    hedgesDelta?: boolean,
  ): Promise<QuoteStreamMessage>;
  watchStream(requestId: string, onView: (view: QuoteStreamMessage) => void, onEnd: () => void): StopWatching;
  accept(
    requestId: string,
    quoteVersion: number,
    side: ClientSide,
    seenPrice: string | null,
  ): Promise<QuoteAcceptanceMessage>;
  acceptPart(
    requestId: string,
    quoteVersion: number,
    side: ClientSide,
    seenPrice: string | null,
    quantity: string,
  ): Promise<QuoteAcceptanceMessage>;
  cancel(requestId: string): Promise<void>;
  startParentOrder(
    option: QuotedOptionRequest,
    side: ClientSide,
    quantity: string,
    quantityStep: string,
    durationInMinutes: number,
    limitPrice: string | null,
  ): Promise<ParentOrderMessage>;
  describeParentOrders(): Promise<ParentOrderMessage[]>;
  stopOwnParentOrder(orderId: string): Promise<ParentOrderMessage>;
}

export type QuoteRequestClient = ClientQuoteRequests & DeskQuoteRequests;

export function clientQuoteRequestsOver(hub: QuoteRequestHub): ClientQuoteRequests {
  return {
    startParentOrder: (option, side, quantity, quantityStep, durationInMinutes, limitPrice) =>
      hub.call(
        "StartParentOrder",
        option.optionId,
        option.underlyingSymbol,
        option.expiryDate,
        String(option.strike),
        option.right,
        side,
        quantity,
        quantityStep,
        durationInMinutes,
        limitPrice,
      ),
    describeParentOrders: () => hub.call("DescribeParentOrders"),
    stopOwnParentOrder: (orderId) => hub.call("StopOwnParentOrder", orderId),
    requestStream: (option, quantity, hedgesDelta = false) =>
      hub.call(
        "RequestStream",
        option.optionId,
        option.underlyingSymbol,
        option.expiryDate,
        String(option.strike),
        option.right,
        quantity,
        hedgesDelta,
      ),
    requestStrategy: (strategyName, option, legs, quantity, hedgesDelta = false) =>
      hub.call(
        "RequestStrategy",
        strategyName,
        option.underlyingSymbol,
        option.expiryDate,
        legs.map((leg) => ({
          OptionId: leg.optionId,
          Strike: String(leg.strike),
          Right: leg.right,
          Ratio: leg.ratio,
          Direction: leg.direction,
          ExpiryDate: leg.expiryDate ?? null,
        })),
        quantity,
        hedgesDelta,
      ),
    watchStream: (requestId, onView, onEnd) => hub.watch("WatchStream", [requestId], onView, onEnd),
    accept: (requestId, quoteVersion, side, seenPrice) => hub.call("Accept", requestId, quoteVersion, side, seenPrice),
    acceptPart: (requestId, quoteVersion, side, seenPrice, quantity) =>
      hub.call("AcceptPart", requestId, quoteVersion, side, seenPrice, quantity),
    cancel: (requestId) => hub.call("Cancel", requestId),
  };
}

export const QuoteRequestClientContext = createContext<QuoteRequestClient | null>(null);

let sharedClientRequests: ClientQuoteRequests | null = null;

export function useClientQuoteRequests(): ClientQuoteRequests {
  const provided = useContext(QuoteRequestClientContext);
  if (provided) {
    return provided;
  }
  sharedClientRequests ??= clientQuoteRequestsOver(sharedQuoteRequestHub());
  return sharedClientRequests;
}
