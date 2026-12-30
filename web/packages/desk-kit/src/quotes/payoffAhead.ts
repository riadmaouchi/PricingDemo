import { expiresAt } from "../chains/expiryCalendar";
import { measureOf, type TraderBoard } from "../chains/traderBoard";
import { type PayoffLeg, payoffAtExpiry } from "./payoff";

export type PayoffMarket = {
  spot: number;
  forward: number;
  yearsToExpiry: number;
  smile: readonly { strike: number; volatility: number }[];
};

export type MarketAhead = { spot: number; yearsAhead: number; volatilityShift: number };

const millisecondsPerYear = 365 * 86_400_000;
const lowestVolatility = 0.01;

const isPositive = (value: number | undefined): value is number =>
  value !== undefined && Number.isFinite(value) && value > 0;

export function payoffMarketOf(board: TraderBoard, nowUnixMilliseconds: number): PayoffMarket | null {
  const yearsToExpiry =
    (expiresAt(board.UnderlyingSymbol, board.ExpiryDate) - nowUnixMilliseconds) / millisecondsPerYear;
  if (board.IsExpired || ![board.SpotPrice, board.Forward, yearsToExpiry].every(isPositive)) {
    return null;
  }
  const volatilities = measureOf(board, "ModelVolatility");
  const byStrike = new Map<number, number>();
  board.Composition.Strikes.forEach((strike, index) => {
    const volatility = volatilities[index];
    if (isPositive(volatility)) {
      byStrike.set(strike, volatility);
    }
  });
  if (byStrike.size === 0 && isPositive(board.ModelVolatility)) {
    byStrike.set(board.Forward, board.ModelVolatility);
  }
  if (byStrike.size === 0) {
    return null;
  }
  return {
    spot: board.SpotPrice,
    forward: board.Forward,
    yearsToExpiry,
    smile: [...byStrike]
      .map(([strike, volatility]) => ({ strike, volatility }))
      .sort((left, right) => left.strike - right.strike),
  };
}

export function volatilityAt(market: PayoffMarket, strike: number): number {
  const above = market.smile.find((point) => point.strike >= strike);
  const below = market.smile.findLast((point) => point.strike <= strike);
  if (above === undefined || below === undefined || above.strike === below.strike) {
    return (above ?? below)?.volatility ?? 0;
  }
  const share = (strike - below.strike) / (above.strike - below.strike);
  return below.volatility + share * (above.volatility - below.volatility);
}

export function cumulativeNormal(deviations: number): number {
  const scaled = 1 / (1 + 0.2316419 * Math.abs(deviations));
  const polynomial =
    scaled *
    (0.31938153 + scaled * (-0.356563782 + scaled * (1.781477937 + scaled * (-1.821255978 + scaled * 1.330274429))));
  const tail = (Math.exp((-deviations * deviations) / 2) / Math.sqrt(2 * Math.PI)) * polynomial;
  return deviations >= 0 ? 1 - tail : tail;
}

const carryOf = (market: PayoffMarket) => Math.log(market.forward / market.spot) / market.yearsToExpiry;

function deviationsAbove(spot: number, strike: number, carry: number, volatility: number, years: number): number {
  return (Math.log(spot / strike) + (carry - volatility ** 2 / 2) * years) / (volatility * Math.sqrt(years));
}

function legValueAhead(leg: PayoffLeg, market: PayoffMarket, ahead: MarketAhead): number {
  const years = market.yearsToExpiry - ahead.yearsAhead;
  const sign = leg.right === "Call" ? 1 : -1;
  if (years <= 0 || ahead.spot <= 0) {
    return Math.max(sign * (ahead.spot - leg.strike), 0);
  }
  const volatility = Math.max(volatilityAt(market, leg.strike) + ahead.volatilityShift, lowestVolatility);
  const carry = carryOf(market);
  const strikeDeviations = deviationsAbove(ahead.spot, leg.strike, carry, volatility, years);
  const spotDeviations = strikeDeviations + volatility * Math.sqrt(years);
  return (
    sign *
    (ahead.spot * cumulativeNormal(sign * spotDeviations) -
      leg.strike * Math.exp(-carry * years) * cumulativeNormal(sign * strikeDeviations))
  );
}

export function gainAhead(
  legs: readonly PayoffLeg[],
  premiumPerPackage: number,
  units: number,
  market: PayoffMarket,
  ahead: MarketAhead,
): number {
  const value = legs.reduce(
    (sum, leg) => sum + (leg.direction === "Buy" ? 1 : -1) * leg.ratio * legValueAhead(leg, market, ahead),
    0,
  );
  return units * (value - premiumPerPackage);
}

function chanceOfEndingBelow(level: number, market: PayoffMarket): number {
  if (level <= 0) {
    return 0;
  }
  if (!Number.isFinite(level)) {
    return 1;
  }
  return cumulativeNormal(
    -deviationsAbove(market.spot, level, carryOf(market), volatilityAt(market, level), market.yearsToExpiry),
  );
}

export function chanceOfGain(
  legs: readonly PayoffLeg[],
  premiumPerPackage: number,
  breakevens: readonly number[],
  market: PayoffMarket,
): number {
  const levels = [0, ...breakevens.filter((level) => level > 0).sort((left, right) => left - right), Infinity];
  return levels.slice(1).reduce((chance, to, index) => {
    const from = levels[index] ?? 0;
    const inside = Number.isFinite(to) ? (from + to) / 2 : from * 2 + market.spot;
    return payoffAtExpiry(legs, premiumPerPackage, 1, inside) > 0
      ? chance + chanceOfEndingBelow(to, market) - chanceOfEndingBelow(from, market)
      : chance;
  }, 0);
}
