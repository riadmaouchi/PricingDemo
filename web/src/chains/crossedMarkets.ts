import { isPositive } from "./positiveNumber";
import type { OptionSideValues, StrikeRow } from "./strikeRows";

export type VenueTakerFee = { ofUnderlying: number; maximumOfPremium: number };

const venueTakerFees: Record<string, VenueTakerFee> = {
  deribit: { ofUnderlying: 0.0003, maximumOfPremium: 0.125 },
  okx: { ofUnderlying: 0.0003, maximumOfPremium: 0.07 },
  binance: { ofUnderlying: 0.0003, maximumOfPremium: 0.1 },
  bybit: { ofUnderlying: 0.0003, maximumOfPremium: 0.125 },
};

export const unknownVenueTakerFee: VenueTakerFee = { ofUnderlying: 0.0003, maximumOfPremium: 0.125 };

export function takerFeeOf(venueNames: readonly string[], code: number): VenueTakerFee {
  const name = venueNames[code];
  return (name ? venueTakerFees[name] : undefined) ?? unknownVenueTakerFee;
}

const venueLabels: Record<string, string> = { deribit: "Deribit", binance: "Binance", bybit: "Bybit", okx: "OKX" };

export type CrossedMarket = {
  buyVenue: string;
  sellVenue: string;
  buyPrice: number;
  sellPrice: number;
  amount: number;
  grossInDollars: number;
  feesInDollars: number;
  netInDollars: number;
};

export type ChainArbitrage = { strike: number; side: "call" | "put"; crossed: CrossedMarket };

export function venueLabelOf(venueNames: readonly string[], code: number): string {
  const name = venueNames[code];
  return name ? (venueLabels[name] ?? name) : "—";
}

export function optionFeeOf(spotPrice: number, premium: number, fee: VenueTakerFee = unknownVenueTakerFee): number {
  return Math.min(fee.ofUnderlying * spotPrice, fee.maximumOfPremium * premium);
}

export function isCrossedMarket(values: OptionSideValues | null): boolean {
  return values !== null && values.BidPrice > 0 && values.AskPrice > 0 && values.BidPrice > values.AskPrice;
}

export function crossedMarketOf(
  values: OptionSideValues | null,
  spotPrice: number,
  venueNames: readonly string[],
): CrossedMarket | null {
  if (!values || !isCrossedMarket(values) || !isPositive(spotPrice)) {
    return null;
  }
  const feesInDollars =
    optionFeeOf(spotPrice, values.AskPrice, takerFeeOf(venueNames, values.AskVenue)) +
    optionFeeOf(spotPrice, values.BidPrice, takerFeeOf(venueNames, values.BidVenue));
  const grossInDollars = values.BidPrice - values.AskPrice;
  const amounts = [values.BidAmount, values.AskAmount].filter((amount) => amount > 0);
  return {
    buyVenue: venueLabelOf(venueNames, values.AskVenue),
    sellVenue: venueLabelOf(venueNames, values.BidVenue),
    buyPrice: values.AskPrice,
    sellPrice: values.BidPrice,
    amount: amounts.length > 0 ? Math.min(...amounts) : Number.NaN,
    grossInDollars,
    feesInDollars,
    netInDollars: grossInDollars - feesInDollars,
  };
}

export function arbitragesOf(
  rows: StrikeRow[],
  spotPrice: number,
  venueNames: readonly string[],
  isMarketReliable: boolean,
  count: number,
): ChainArbitrage[] {
  if (!isMarketReliable) {
    return [];
  }
  return rows
    .flatMap((row) =>
      (["call", "put"] as const).map((side) => ({
        strike: row.strike,
        side,
        crossed: crossedMarketOf(row[side], spotPrice, venueNames),
      })),
    )
    .filter(
      (arbitrage): arbitrage is ChainArbitrage => arbitrage.crossed !== null && arbitrage.crossed.netInDollars > 0,
    )
    .sort((left, right) => right.crossed.netInDollars - left.crossed.netInDollars)
    .slice(0, count);
}
