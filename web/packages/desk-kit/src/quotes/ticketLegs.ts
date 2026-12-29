import type { PayoffLeg } from "./payoff";
import type { QuoteStreamMessage } from "./quoteStreams";
import { type DescribedLeg, type StrategyKind, strategyNames } from "./strategies";

export function shownLegsOf(
  stream: QuoteStreamMessage | null,
  strategyKind: StrategyKind,
  legs: readonly DescribedLeg[] | null,
): readonly DescribedLeg[] | null {
  if (stream && stream.Legs.length > 1) {
    return stream.Legs.map((leg) => ({
      strike: leg.Strike,
      right: leg.Right,
      ratio: leg.Ratio,
      direction: leg.Direction,
      expiryDate: leg.ExpiryDate,
    }));
  }
  return stream === null && strategyKind !== "Option" && legs ? legs : null;
}

export function payoffLegsOf(
  shownLegs: readonly DescribedLeg[] | null,
  option: { strike: number; right: string },
): PayoffLeg[] | null {
  const legs = shownLegs ?? [
    { strike: option.strike, right: option.right, ratio: 1, direction: "Buy", expiryDate: null },
  ];
  if (new Set(legs.map((leg) => leg.expiryDate ?? "")).size > 1) {
    return null;
  }
  return legs.map((leg) => ({
    strike: Number(leg.strike),
    right: leg.right === "Put" ? "Put" : "Call",
    ratio: leg.ratio,
    direction: leg.direction === "Sell" ? "Sell" : "Buy",
  }));
}

export function kindOfName(strategyName: string): StrategyKind {
  return (
    (Object.entries(strategyNames).find(([, name]) => name === strategyName)?.[0] as StrategyKind | undefined) ??
    "Option"
  );
}
