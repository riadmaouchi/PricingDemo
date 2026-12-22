import { amountOf, isOpen, type QuoteStreamMessage } from "./quoteStreams";

export type RequestUrgency = "expiring" | "open" | "settled";

export const expiringWithinMilliseconds = 15_000;

export function timeLeftInSeconds(stream: QuoteStreamMessage, now: number): number {
  return Math.max(0, Math.ceil((stream.ExpiresAtUnixMilliseconds - now) / 1_000));
}

export function lifetimeLeftOf(stream: QuoteStreamMessage, now: number): number {
  const requestedAt = stream.Decisions.find((decision) => decision.Kind === "Requested")?.AtUnixMilliseconds;
  const lifetime = requestedAt === undefined ? 0 : stream.ExpiresAtUnixMilliseconds - requestedAt;
  if (!isOpen(stream) || lifetime <= 0) {
    return 0;
  }
  return Math.min(1, Math.max(0, (stream.ExpiresAtUnixMilliseconds - now) / lifetime));
}

export function settledAtOf(stream: Pick<QuoteStreamMessage, "Decisions" | "ExpiresAtUnixMilliseconds">): number {
  const decidedAt = stream.Decisions.map((decision) => decision.AtUnixMilliseconds);
  return decidedAt.length === 0 ? stream.ExpiresAtUnixMilliseconds : Math.max(...decidedAt);
}

export function startOfTheDayOf(now: number): number {
  const day = new Date(now);
  day.setHours(0, 0, 0, 0);
  return day.getTime();
}

export function settledTodayOf(streams: readonly QuoteStreamMessage[], now: number): QuoteStreamMessage[] {
  const startOfToday = startOfTheDayOf(now);
  return streams.filter((stream) => !isOpen(stream) && settledAtOf(stream) >= startOfToday);
}

const searchable = (text: string) =>
  text
    .normalize("NFD")
    .replaceAll(/[\u0300-\u036f]/g, "")
    .toLowerCase();

export function inboxSearchTextOf(stream: QuoteStreamMessage, statusLabel: string): string {
  const legs = stream.Legs.map((leg) => `${leg.Strike} ${leg.Right} ${leg.ExpiryDate}`);
  return searchable(
    [
      clientLabelOf(stream),
      stream.ClientId,
      stream.UnderlyingSymbol,
      stream.ExpiryDate,
      stream.Strike,
      stream.Right,
      stream.StrategyName,
      ...legs,
      statusLabel,
    ].join(" "),
  );
}

export function matchesInboxSearch(searchText: string, query: string): boolean {
  return searchable(query)
    .split(/\s+/)
    .filter((word) => word.length > 0)
    .every((word) => searchText.includes(word));
}

export function clientLabelOf(stream: Pick<QuoteStreamMessage, "ClientId" | "ClientName">): string {
  const name = stream.ClientName?.trim();
  return name ? name : stream.ClientId.slice(0, 8);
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

export { passReasonCodes as passReasons } from "./quoteStreams";

export type InboxSelection = { requestId: string | null; isChosenSettled: boolean };

export const noInboxSelection: InboxSelection = { requestId: null, isChosenSettled: false };

export function inboxSelectionOf(stream: QuoteStreamMessage | null): InboxSelection {
  return stream === null ? noInboxSelection : { requestId: stream.RequestId, isChosenSettled: !isOpen(stream) };
}

export function selectedRequestOf(
  shown: readonly QuoteStreamMessage[],
  selection: InboxSelection,
): QuoteStreamMessage | null {
  const chosen = shown.find((stream) => stream.RequestId === selection.requestId);
  if (chosen !== undefined && (isOpen(chosen) || selection.isChosenSettled)) {
    return chosen;
  }
  return shown.find(isOpen) ?? chosen ?? shown[0] ?? null;
}
