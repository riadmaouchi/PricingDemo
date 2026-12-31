import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";

export type SpotHistoryMessage = Wire.SpotHistoryMessage;

export type SpotChange = { amount: number; ratio: number };

const spotHistoryRefreshInMilliseconds = 60_000;

export async function describeSpotHistory(underlyingSymbol: string): Promise<SpotHistoryMessage> {
  return invokeOnOptionChainHub(await optionChainConnection.connected(), "DescribeSpotHistory", underlyingSymbol);
}

export function useSpotHistory(
  underlyingSymbol: string,
  readSpotHistory = describeSpotHistory,
  refreshInMilliseconds = spotHistoryRefreshInMilliseconds,
) {
  return useQuery({
    queryKey: ["spot-history", underlyingSymbol],
    queryFn: () => readSpotHistory(underlyingSymbol),
    enabled: underlyingSymbol !== "",
    refetchInterval: refreshInMilliseconds,
  });
}

const isPrice = (value: number | null | undefined): value is number =>
  value !== null && value !== undefined && Number.isFinite(value) && value > 0;

export function changeOverADayOf(spot: number, priceADayBefore: number | null | undefined): SpotChange | null {
  if (!isPrice(spot) || !isPrice(priceADayBefore)) {
    return null;
  }
  return { amount: spot - priceADayBefore, ratio: spot / priceADayBefore - 1 };
}

export function directionOf(change: SpotChange | null): "up" | "down" | "flat" {
  if (change === null || change.amount === 0) {
    return "flat";
  }
  return change.amount > 0 ? "up" : "down";
}

export function sparklineOf(prices: readonly number[], width: number, height: number): string {
  const shown = prices.filter(isPrice);
  if (shown.length < 2) {
    return "";
  }
  const lowest = Math.min(...shown);
  const range = Math.max(...shown) - lowest;
  const step = width / (shown.length - 1);
  return shown
    .map((price, index) => {
      const x = index * step;
      const y = range === 0 ? height / 2 : height - ((price - lowest) / range) * height;
      return `${index === 0 ? "M" : "L"}${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(" ");
}

export function atTheMoneyVolatilityOf(rows: readonly StrikeRow[], forward: number): number | null {
  if (!isPrice(forward)) {
    return null;
  }
  const quoted = rows.filter((row) =>
    [row.call?.MidImpliedVolatility, row.put?.MidImpliedVolatility].some((volatility) => isPrice(volatility)),
  );
  const nearest = quoted.reduce<StrikeRow | null>(
    (best, row) => (best === null || Math.abs(row.strike - forward) < Math.abs(best.strike - forward) ? row : best),
    null,
  );
  if (nearest === null) {
    return null;
  }
  const volatilities = [nearest.call?.MidImpliedVolatility, nearest.put?.MidImpliedVolatility].filter(isPrice);
  return volatilities.reduce((sum, volatility) => sum + volatility, 0) / volatilities.length;
}
