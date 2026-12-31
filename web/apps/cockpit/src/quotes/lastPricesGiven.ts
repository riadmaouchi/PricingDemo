import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import type * as Wire from "@pricing/desk-kit/wire/requestHistoryApi.generated";

type PricedLeg = Pick<Wire.ArchivedLegResponse, "optionId" | "ratio" | "direction">;

export type RequestPricedBefore = Pick<
  Wire.ArchivedRequestResponse,
  "requestId" | "quantity" | "settledAt" | "outcome" | "tradeSide" | "tradePrice" | "lastBid" | "lastAsk"
> & { legs: PricedLeg[] };

export type PriceGivenOutcome = "bought" | "sold" | "cancelled" | "expired" | "rejected";

export type PriceGiven = {
  requestId: string;
  settledAt: number;
  quantity: number;
  bid: number | null;
  ask: number | null;
  outcome: PriceGivenOutcome;
};

export const mostRequestsSearched = 200;

export const pricesShown = 3;

export function requestsOfTheClientPath(clientId: string, underlyingSymbol: string): string {
  return `/api/request-history?clientId=${encodeURIComponent(clientId)}&underlyingSymbol=${encodeURIComponent(underlyingSymbol)}&limit=${mostRequestsSearched}`;
}

export function readRequestsOfTheClient(clientId: string, underlyingSymbol: string): Promise<RequestPricedBefore[]> {
  return readFromGateway<RequestPricedBefore[]>(requestsOfTheClientPath(clientId, underlyingSymbol));
}

const packageKeyOf = (legs: readonly PricedLeg[]) =>
  legs
    .map((leg) => (legs.length === 1 ? leg.optionId : `${leg.optionId} ${leg.ratio} ${leg.direction}`))
    .toSorted((left, right) => left.localeCompare(right))
    .join("|");

const requestedPackageKeyOf = (stream: QuoteStreamMessage) =>
  packageKeyOf(stream.Legs.map((leg) => ({ optionId: leg.OptionId, ratio: leg.Ratio, direction: leg.Direction })));

const untradedOutcomes = { Cancelled: "cancelled", Expired: "expired", Rejected: "rejected" } as const;

function outcomeOf(request: RequestPricedBefore): PriceGivenOutcome {
  if (request.outcome === "Traded") {
    return request.tradeSide === "Sell" ? "sold" : "bought";
  }
  return untradedOutcomes[request.outcome];
}

function priceGivenOf(request: RequestPricedBefore): PriceGiven {
  const outcome = outcomeOf(request);
  return {
    requestId: request.requestId,
    settledAt: Date.parse(request.settledAt),
    quantity: request.quantity,
    bid: request.lastBid ?? (outcome === "sold" ? request.tradePrice : null),
    ask: request.lastAsk ?? (outcome === "bought" ? request.tradePrice : null),
    outcome,
  };
}

export function lastPricesGivenOn(stream: QuoteStreamMessage, requests: readonly RequestPricedBefore[]): PriceGiven[] {
  const requested = requestedPackageKeyOf(stream);
  return requests
    .filter((request) => request.requestId !== stream.RequestId && packageKeyOf(request.legs) === requested)
    .map(priceGivenOf)
    .filter((given) => given.bid !== null || given.ask !== null)
    .toSorted((left, right) => right.settledAt - left.settledAt)
    .slice(0, pricesShown);
}
