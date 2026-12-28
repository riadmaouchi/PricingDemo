import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import { type MarketReading, thirtyDayVolatilityOf } from "./alertRules";

export async function readMarketOf(underlyingSymbol: string): Promise<MarketReading> {
  const connection = await optionChainConnection.connected();
  const [history, structure] = await Promise.all([
    invokeOnOptionChainHub(connection, "DescribeSpotHistory", underlyingSymbol),
    invokeOnOptionChainHub(connection, "DescribeVolatilityTermStructure", underlyingSymbol),
  ]);
  return { spot: history.Spot, volatility: structure ? thirtyDayVolatilityOf(structure.Points) : null };
}
