import type { OptionInFocus } from "@pricing/desk-kit/chains/chainFocus";
import type { ChainSelection } from "@pricing/desk-kit/chains/useOptionChainStream";
import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";

export function optionsOfTheRequest(stream: QuoteStreamMessage): OptionInFocus[] {
  return stream.Legs.map((leg) => ({
    underlyingSymbol: stream.UnderlyingSymbol,
    expiryDate: leg.ExpiryDate ?? stream.ExpiryDate,
    strike: Number(leg.Strike),
    side: leg.Right === "Put" ? "put" : "call",
  }));
}

export function chainOfTheRequest(stream: QuoteStreamMessage): ChainSelection {
  return {
    underlyingSymbol: stream.UnderlyingSymbol,
    expiryDate: stream.Legs[0]?.ExpiryDate ?? stream.ExpiryDate,
  };
}
