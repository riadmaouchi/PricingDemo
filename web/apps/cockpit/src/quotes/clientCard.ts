import { amountOf, isOpen, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";

export type ClientCard = {
  clientId: string;
  requests: number;
  open: number;
  traded: number;
  hitRatio: number | null;
  tradedContracts: number;
  bought: number;
  sold: number;
};

const answeredByTheClient = (stream: QuoteStreamMessage) =>
  stream.Status === "Accepted" || stream.Status === "Cancelled" || stream.Status === "Expired";

export function clientCardOf(clientId: string, streams: readonly QuoteStreamMessage[]): ClientCard {
  const ofTheClient = streams.filter((stream) => stream.ClientId === clientId);
  const answered = ofTheClient.filter(answeredByTheClient);
  const traded = ofTheClient.filter((stream) => stream.Status === "Accepted");
  return {
    clientId,
    requests: ofTheClient.length,
    open: ofTheClient.filter(isOpen).length,
    traded: traded.length,
    hitRatio: answered.length === 0 ? null : traded.length / answered.length,
    tradedContracts: traded.reduce((total, stream) => total + amountOf(stream.Quantity), 0),
    bought: traded.filter((stream) => stream.TradeSide === "Buy").length,
    sold: traded.filter((stream) => stream.TradeSide === "Sell").length,
  };
}

export function clientTiersOf(lines: readonly { ClientId: string; Tier: string }[]): ReadonlyMap<string, string> {
  return new Map(lines.map((line) => [line.ClientId, line.Tier]));
}
