import { priceDecimalsOf } from "@pricing/desk-kit/chains/chainPrecision";
import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import {
  amountOf,
  amountToWire,
  isStrategy,
  type QuoteStreamMessage,
  signedAmountToWire,
} from "@pricing/desk-kit/quotes/quoteStreams";
import { priceAtVolatility, type ValueAtVolatility, valueAtVolatilityOf, volatilityAtPrice } from "./volatilityPricing";

export const quoteUnits = ["volatility", "dollars", "underlying"] as const;
export type QuoteUnit = (typeof quoteUnits)[number];
export type QuoteSide = "bid" | "ask";

export const quoteUnitStorageKey = "pricing-desk.quote-unit";

const volatilityDecimals = 2;
const underlyingDecimals = 5;

export type UnitConversion = {
  known: ValueAtVolatility | null;
  spot: number | null;
  tick: number;
  isSigned: boolean;
};

export function unitConversionOf(stream: QuoteStreamMessage, nowUnixMilliseconds: number): UnitConversion {
  const spot = stream.DeskPricing?.PricedWith[0]?.SpotPrice ?? Number.NaN;
  return {
    known: valueAtVolatilityOf(stream, nowUnixMilliseconds),
    spot: spot > 0 ? spot : null,
    tick: amountOf(stream.TickSize),
    isSigned: isStrategy(stream),
  };
}

export function unitsOfferedBy(conversion: UnitConversion): QuoteUnit[] {
  return quoteUnits.filter(
    (unit) =>
      unit === "dollars" ||
      (unit === "volatility" && conversion.known !== null) ||
      (unit === "underlying" && conversion.spot !== null),
  );
}

export function inUnit(conversion: UnitConversion, price: number | null, unit: QuoteUnit): number | null {
  if (price === null || unit === "dollars") {
    return price;
  }
  if (unit === "underlying") {
    return conversion.spot === null ? null : price / conversion.spot;
  }
  const volatility = conversion.known === null ? null : volatilityAtPrice(conversion.known, price);
  return volatility === null ? null : volatility * 100;
}

function inDollars(conversion: UnitConversion, amount: number, unit: QuoteUnit): number | null {
  if (unit === "dollars") {
    return amount;
  }
  if (unit === "underlying") {
    return conversion.spot === null ? null : amount * conversion.spot;
  }
  return conversion.known === null ? null : priceAtVolatility(conversion.known, amount / 100);
}

export function decimalsOf(unit: QuoteUnit, tick: number): number {
  if (unit === "dollars") {
    return priceDecimalsOf(tick);
  }
  return unit === "volatility" ? volatilityDecimals : underlyingDecimals;
}

export function onTheTickOf(side: QuoteSide, price: number, tick: number): number {
  const ticks = Number((price / tick).toFixed(6));
  return Number(((side === "bid" ? Math.floor(ticks) : Math.ceil(ticks)) * tick).toFixed(priceDecimalsOf(tick)));
}

export function typedPriceOf(
  conversion: UnitConversion,
  side: QuoteSide,
  typed: string,
  unit: QuoteUnit,
  language: DeskLanguage,
): number | null {
  const wire = conversion.isSigned ? signedAmountToWire(typed, language) : amountToWire(typed, language);
  const price = wire === null ? null : inDollars(conversion, Number(wire), unit);
  if (price === null || Number.isNaN(conversion.tick) || conversion.tick <= 0) {
    return null;
  }
  const onTheTick = onTheTickOf(side, price, conversion.tick);
  return conversion.isSigned || onTheTick > 0 ? onTheTick : null;
}

export function asTyped(
  conversion: UnitConversion,
  price: number | null,
  unit: QuoteUnit,
  language: DeskLanguage,
): string {
  const amount = inUnit(conversion, price, unit);
  if (amount === null) {
    return "";
  }
  const text = amount.toFixed(decimalsOf(unit, conversion.tick));
  return language === "fr" ? text.replace(".", ",") : text;
}

export function storedQuoteUnit(): QuoteUnit {
  try {
    const stored = window.localStorage.getItem(quoteUnitStorageKey);
    return quoteUnits.find((unit) => unit === stored) ?? "volatility";
  } catch {
    return "volatility";
  }
}

export function storeQuoteUnit(unit: QuoteUnit) {
  try {
    window.localStorage.setItem(quoteUnitStorageKey, unit);
  } catch {
    return;
  }
}
