import { amountOf, isOpen, type QuoteStreamMessage } from "./quoteStreams";

export type RequestUrgency = "expiring" | "open" | "settled";

export const expiringWithinMilliseconds = 15_000;

export function timeLeftInSeconds(stream: QuoteStreamMessage, now: number): number {
  return Math.max(0, Math.ceil((stream.ExpiresAtUnixMilliseconds - now) / 1_000));
}

export function urgencyOf(stream: QuoteStreamMessage, now: number): RequestUrgency {
  if (!isOpen(stream)) {
    return "settled";
  }
  return stream.ExpiresAtUnixMilliseconds - now <= expiringWithinMilliseconds ? "expiring" : "open";
}

export function inboxOrder(streams: readonly QuoteStreamMessage[]): QuoteStreamMessage[] {
  return [...streams].sort((left, right) => {
    const openFirst = Number(isOpen(right)) - Number(isOpen(left));
    if (openFirst !== 0) {
      return openFirst;
    }
    return isOpen(left)
      ? left.ExpiresAtUnixMilliseconds - right.ExpiresAtUnixMilliseconds
      : right.ExpiresAtUnixMilliseconds - left.ExpiresAtUnixMilliseconds;
  });
}

export type PriceAgainstTheMarket = {
  bidEdgeInTicks: number | null;
  askEdgeInTicks: number | null;
  bidAgainstScreenInTicks: number | null;
  askAgainstScreenInTicks: number | null;
  isThroughTheMarket: boolean;
};

const inTicks = (difference: number, tick: number) => Math.round((difference / tick) * 10) / 10;

const optionalAmount = (wire: string | null) => (wire === null ? null : amountOf(wire));

export function priceAgainstTheMarketOf(stream: QuoteStreamMessage): PriceAgainstTheMarket {
  const tick = amountOf(stream.TickSize);
  const fair = stream.TheoreticalValue > 0 ? stream.TheoreticalValue : null;
  const [bid, ask, screenBid, screenAsk] = [stream.Bid, stream.Ask, stream.ScreenBid, stream.ScreenAsk].map(
    optionalAmount,
  );
  const differenceInTicks = (higher: number | null | undefined, lower: number | null | undefined) =>
    higher === null || higher === undefined || lower === null || lower === undefined || tick <= 0
      ? null
      : inTicks(higher - lower, tick);
  return {
    bidEdgeInTicks: differenceInTicks(fair, bid),
    askEdgeInTicks: differenceInTicks(ask, fair),
    bidAgainstScreenInTicks: differenceInTicks(bid, screenBid),
    askAgainstScreenInTicks: differenceInTicks(screenAsk, ask),
    isThroughTheMarket:
      (bid !== null && bid !== undefined && screenAsk !== null && screenAsk !== undefined && bid > screenAsk) ||
      (ask !== null && ask !== undefined && screenBid !== null && screenBid !== undefined && ask < screenBid),
  };
}

export function arrivedRequestsOf(
  known: ReadonlySet<string>,
  streams: readonly QuoteStreamMessage[],
): QuoteStreamMessage[] {
  return streams.filter((stream) => isOpen(stream) && !known.has(stream.RequestId));
}

export function titleWithUnseen(title: string, unseen: number): string {
  const bare = title.replace(/^\(\d+\) /, "");
  return unseen > 0 ? `(${unseen}) ${bare}` : bare;
}

export const passReasons = ["sizeTooLarge", "marketTooFast", "noAppetite"] as const;
