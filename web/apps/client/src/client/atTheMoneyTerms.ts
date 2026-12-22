import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";
import { useQuery } from "@tanstack/react-query";

export type AtTheMoneyTermPoint = Wire.AtTheMoneyTermPointMessage;

export type AtTheMoneyTerm = { days: number; volatility: number };

const daysPerYear = 365;
const shownTerms = 6;
const termsRefreshInMilliseconds = 60_000;

export async function describeAtTheMoneyTerms(underlyingSymbol: string): Promise<AtTheMoneyTermPoint[]> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribeAtTheMoneyTermStructure",
    underlyingSymbol,
  );
}

export function useAtTheMoneyTerms(underlyingSymbol: string, readTerms = describeAtTheMoneyTerms) {
  return useQuery({
    queryKey: ["at-the-money-terms", underlyingSymbol],
    queryFn: () => readTerms(underlyingSymbol),
    refetchInterval: termsRefreshInMilliseconds,
  });
}

export function atTheMoneyTermsOf(points: readonly AtTheMoneyTermPoint[]): AtTheMoneyTerm[] {
  return points
    .filter(
      (point) =>
        Number.isFinite(point.YearsToExpiry) &&
        point.YearsToExpiry > 0 &&
        Number.isFinite(point.AtTheMoneyVolatility) &&
        point.AtTheMoneyVolatility > 0,
    )
    .map((point) => ({
      days: Math.max(1, Math.round(point.YearsToExpiry * daysPerYear)),
      volatility: point.AtTheMoneyVolatility,
    }))
    .sort((left, right) => left.days - right.days)
    .slice(0, shownTerms);
}
