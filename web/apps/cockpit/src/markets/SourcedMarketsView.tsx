import { MarketDataProviders } from "@pricing/desk-kit/desk/MarketDataProviders";
import { MarketsView } from "@pricing/desk-kit/desk/MarketsView";

export function SourcedMarketsView({ underlyingSymbol }: Readonly<{ underlyingSymbol: string }>) {
  return (
    <MarketsView underlyingSymbol={underlyingSymbol}>
      <MarketDataProviders sections={["listings", "volatility", "rates"]} />
    </MarketsView>
  );
}
