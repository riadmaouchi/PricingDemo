import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import type { StrategyLegMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export type TwoWayPrice = { bid: number | null; ask: number | null };

export function requestOfTheLegAlone(stream: QuoteStreamMessage, leg: StrategyLegMessage): QuoteStreamMessage {
  const priced = stream.DeskPricing?.PricedWith.find((trace) => trace.OptionId === leg.OptionId);
  return {
    ...stream,
    Legs: [],
    Strike: leg.Strike,
    ExpiryDate: leg.ExpiryDate ?? stream.ExpiryDate,
    TheoreticalValue: priced?.TheoreticalValue ?? Number.NaN,
    ScreenBid: priced?.ScreenBid ?? null,
    ScreenAsk: priced?.ScreenAsk ?? null,
    DeskPricing: stream.DeskPricing && { ...stream.DeskPricing, PricedWith: priced ? [priced] : [] },
  };
}

export function packagePriceOf(
  legs: readonly Pick<StrategyLegMessage, "Direction" | "Ratio">[],
  prices: readonly TwoWayPrice[],
): TwoWayPrice {
  const total = (whenBought: "bid" | "ask") => {
    let sum = 0;
    for (const [index, leg] of legs.entries()) {
      const isBought = leg.Direction === "Buy";
      const opposite = whenBought === "bid" ? "ask" : "bid";
      const price = prices[index]?.[isBought ? whenBought : opposite] ?? null;
      if (price === null) {
        return null;
      }
      sum += (isBought ? 1 : -1) * leg.Ratio * price;
    }
    return sum;
  };
  return { bid: total("bid"), ask: total("ask") };
}

export function areQuotable(prices: readonly TwoWayPrice[]): boolean {
  return prices.every(({ bid, ask }) => bid !== null && ask !== null && bid > 0 && bid < ask);
}
