import { amountOf, isOpen, isStrategy, type QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { priceAtVolatility, type ValueAtVolatility, valueAtVolatilityOf, valueOfTheLegOf } from "./volatilityPricing";

export type VolatilityChange = { level: number; slope: number; expiryDate: string | null };

export type PriceAfterAChange = { fair: number; bid: number | null; ask: number | null };

export const reasonThresholdInPoints = 2;
export const largestChangeInPoints = 10;

const moneynessOfTheSlope = 0.1;

type ValuedLeg = { known: ValueAtVolatility; contracts: number; expiryDate: string };

export function expiriesOf(stream: QuoteStreamMessage): string[] {
  const legs = isStrategy(stream) ? stream.Legs.map((leg) => leg.ExpiryDate ?? stream.ExpiryDate) : [];
  return [...new Set(legs.length === 0 ? [stream.ExpiryDate] : legs)].sort((left, right) => left.localeCompare(right));
}

export function openRequestsOn(
  streams: readonly QuoteStreamMessage[],
  underlyingSymbol: string,
  expiryDate: string,
): number {
  return streams.filter(
    (stream) =>
      isOpen(stream) && stream.UnderlyingSymbol === underlyingSymbol && expiriesOf(stream).includes(expiryDate),
  ).length;
}

function valuedLegsOf(stream: QuoteStreamMessage, now: number): ValuedLeg[] | null {
  if (!isStrategy(stream)) {
    const known = valueAtVolatilityOf(stream, now);
    return known === null ? null : [{ known, contracts: 1, expiryDate: stream.ExpiryDate }];
  }
  const legs = stream.Legs.map((leg) => {
    const expiryDate = leg.ExpiryDate ?? stream.ExpiryDate;
    const known = valueOfTheLegOf(stream, leg.OptionId, Number(leg.Strike), expiryDate, now);
    return known === null ? null : { known, contracts: leg.Direction === "Buy" ? leg.Ratio : -leg.Ratio, expiryDate };
  });
  return legs.every((leg) => leg !== null) ? legs : null;
}

export function volatilityAfter(known: ValueAtVolatility, change: VolatilityChange): number {
  const slope = (change.slope * Math.log(known.strike / known.forward)) / moneynessOfTheSlope;
  return known.volatility + (change.level + slope) / 100;
}

function fairAfter(stream: QuoteStreamMessage, change: VolatilityChange, now: number): number | null {
  const legs = valuedLegsOf(stream, now);
  if (legs === null) {
    return null;
  }
  let fair = stream.TheoreticalValue;
  for (const { known, contracts, expiryDate } of legs) {
    if (change.expiryDate !== null && change.expiryDate !== expiryDate) {
      continue;
    }
    const value = priceAtVolatility(known, volatilityAfter(known, change));
    if (value === null) {
      return null;
    }
    fair += contracts * (value - known.value);
  }
  return fair;
}

export function priceAfter(
  stream: QuoteStreamMessage,
  change: VolatilityChange,
  now: number,
): PriceAfterAChange | null {
  const fair = fairAfter(stream, change, now);
  if (fair === null) {
    return null;
  }
  const [bid, ask] = [stream.Bid, stream.Ask].map((wire) => (wire === null ? null : amountOf(wire))) as [
    number | null,
    number | null,
  ];
  if (stream.Mode === "Manual") {
    return { fair, bid: bid !== null && bid <= fair ? bid : null, ask: ask !== null && ask >= fair ? ask : null };
  }
  const tick = amountOf(stream.TickSize);
  const move = (Math.round(fair / tick) - Math.round(stream.TheoreticalValue / tick)) * tick;
  const moved = (price: number | null) => {
    const next = price === null ? null : Math.round((price + move) / tick) * tick;
    return next === null || (!isStrategy(stream) && next <= 0) ? null : next;
  };
  return { fair, bid: moved(bid), ask: moved(ask) };
}
