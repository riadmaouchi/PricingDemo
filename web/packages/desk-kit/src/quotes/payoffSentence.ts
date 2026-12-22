import { type PayoffLeg, payoffAtExpiry, payoffSummaryOf } from "./payoff";

export type ProfitZone =
  | { kind: "above"; level: number }
  | { kind: "below"; level: number }
  | { kind: "between"; low: number; high: number }
  | { kind: "outside"; low: number; high: number }
  | { kind: "always" }
  | { kind: "never" };

export type PayoffSentence = {
  premium: { kind: "pays" | "receives"; amount: number };
  mostLoss: number | null;
  profit: ProfitZone;
};

export function payoffSentenceOf(
  legs: readonly PayoffLeg[],
  premiumPerPackage: number,
  quantity: number,
): PayoffSentence {
  const summary = payoffSummaryOf(legs, premiumPerPackage, quantity);
  const total = premiumPerPackage * quantity;
  const valueAt = (spot: number) => payoffAtExpiry(legs, premiumPerPackage, quantity, spot);
  const highestStrike = Math.max(...legs.map((leg) => leg.strike));
  const levels = [...summary.breakevens].sort((left, right) => left - right);
  const [low, high] = [levels[0], levels.at(-1)];
  let profit: ProfitZone;
  if (low === undefined || high === undefined) {
    profit = valueAt(highestStrike) > 0 ? { kind: "always" } : { kind: "never" };
  } else if (levels.length === 1) {
    profit = valueAt(low * 2 + highestStrike) > 0 ? { kind: "above", level: low } : { kind: "below", level: low };
  } else {
    profit = valueAt((low + high) / 2) > 0 ? { kind: "between", low, high } : { kind: "outside", low, high };
  }
  return {
    premium: { kind: total >= 0 ? "pays" : "receives", amount: Math.abs(total) },
    mostLoss: summary.maxLoss === null ? null : Math.abs(summary.maxLoss),
    profit,
  };
}
