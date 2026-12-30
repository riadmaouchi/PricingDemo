import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import { isStrategy, type QuoteStreamMessage, volatilityShiftOf } from "@pricing/desk-kit/quotes/quoteStreams";

export type ValueAtVolatility = {
  value: number;
  volatility: number;
  vega: number;
  vegaVolatility: number;
  forward: number;
  strike: number;
  yearsToExpiry: number;
};

const millisecondsPerYear = 365 * 86_400_000;
const lowestVolatility = 0.01;
const highestVolatility = 5;
const integrationSteps = 32;
const searchSteps = 50;

export function yearsToExpiryOf(underlyingSymbol: string, expiryDate: string, nowUnixMilliseconds: number): number {
  return (expiresAt(underlyingSymbol, expiryDate) - nowUnixMilliseconds) / millisecondsPerYear;
}

export function isPriceableAtAVolatility(known: ValueAtVolatility): boolean {
  return (
    Number.isFinite(known.value) &&
    known.value > 0 &&
    [known.volatility, known.vegaVolatility, known.vega, known.forward, known.strike, known.yearsToExpiry].every(
      (figure) => Number.isFinite(figure) && figure > 0,
    )
  );
}

export function valueOfTheLegOf(
  stream: QuoteStreamMessage,
  optionId: string,
  strike: number,
  expiryDate: string,
  nowUnixMilliseconds: number,
): ValueAtVolatility | null {
  const leg = stream.DeskPricing?.PricedWith.find((priced) => priced.OptionId === optionId);
  if (leg === undefined) {
    return null;
  }
  const known = {
    value: leg.TheoreticalValue,
    volatility: leg.ModelVolatility,
    vega: leg.Vega,
    vegaVolatility: leg.ModelVolatility - volatilityShiftOf(stream) / 100,
    forward: leg.Forward,
    strike,
    yearsToExpiry: yearsToExpiryOf(stream.UnderlyingSymbol, expiryDate, nowUnixMilliseconds),
  };
  return isPriceableAtAVolatility(known) ? known : null;
}

export function valueAtVolatilityOf(stream: QuoteStreamMessage, nowUnixMilliseconds: number): ValueAtVolatility | null {
  const leg = stream.DeskPricing?.PricedWith[0];
  return isStrategy(stream) || leg === undefined
    ? null
    : valueOfTheLegOf(stream, leg.OptionId, Number(stream.Strike), stream.ExpiryDate, nowUnixMilliseconds);
}

function vegaOf(known: ValueAtVolatility): (volatility: number) => number {
  const logMoneyness = Math.log(known.forward / known.strike);
  const halfSquaredDistance = (volatility: number) => {
    const deviation = volatility * Math.sqrt(known.yearsToExpiry);
    return (logMoneyness / deviation + deviation / 2) ** 2 / 2;
  };
  const reference = halfSquaredDistance(known.vegaVolatility);
  return (volatility) => known.vega * Math.exp(reference - halfSquaredDistance(volatility));
}

export function priceAtVolatility(known: ValueAtVolatility, volatility: number): number | null {
  if (!(volatility >= lowestVolatility && volatility <= highestVolatility)) {
    return null;
  }
  const vega = vegaOf(known);
  const step = (volatility - known.volatility) / integrationSteps;
  let weighted = vega(known.volatility) + vega(volatility);
  for (let index = 1; index < integrationSteps; index++) {
    weighted += (index % 2 === 0 ? 2 : 4) * vega(known.volatility + index * step);
  }
  return Math.max(0, known.value + (step / 3) * weighted);
}

export function volatilityAtPrice(known: ValueAtVolatility, price: number | null): number | null {
  const cheapest = priceAtVolatility(known, lowestVolatility);
  const dearest = priceAtVolatility(known, highestVolatility);
  if (price === null || cheapest === null || dearest === null || !(price > cheapest && price < dearest)) {
    return null;
  }
  let [low, high] = [lowestVolatility, highestVolatility];
  for (let step = 0; step < searchSteps; step++) {
    const middle = (low + high) / 2;
    if ((priceAtVolatility(known, middle) ?? 0) < price) {
      low = middle;
    } else {
      high = middle;
    }
  }
  return (low + high) / 2;
}
