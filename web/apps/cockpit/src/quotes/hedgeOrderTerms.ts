import type { DeskLanguage } from "@pricing/desk-kit/i18n/deskLanguage";
import { amountToWire } from "@pricing/desk-kit/quotes/quoteStreams";
import { hedgeDurationOf, participationRateOf } from "./hedgeOrderProgress";

export type HedgeStrategy = "Twap" | "Vwap" | "Pov" | "Resting";

export type TypedHedgeOrder = {
  strategy: HedgeStrategy;
  duration: string;
  limit: string;
  participation: string;
  shown: string;
};

export type HedgeOrderTerms = {
  Strategy: HedgeStrategy;
  DurationInMinutes: number;
  LimitPrice: string | null;
  ParticipationRate: string | null;
  ShownSize: string | null;
};

type InvalidHedgeOrder = "hedgeOrderInvalid" | "hedgeParticipationInvalid" | "hedgeRestingInvalid";

function optionalAmountOf(text: string, language: DeskLanguage): string | null | undefined {
  return text.trim() === "" ? null : (amountToWire(text, language) ?? undefined);
}

export function hedgeOrderTermsOf(
  { strategy, duration, limit, participation, shown }: TypedHedgeOrder,
  language: DeskLanguage,
): HedgeOrderTerms | InvalidHedgeOrder {
  const minutes = hedgeDurationOf(duration);
  const limitPrice = optionalAmountOf(limit, language);
  if (minutes === null || limitPrice === undefined) {
    return "hedgeOrderInvalid";
  }
  const participationRate = strategy === "Pov" ? participationRateOf(participation, language) : null;
  if (strategy === "Pov" && participationRate === null) {
    return "hedgeParticipationInvalid";
  }
  const shownSize = strategy === "Resting" ? optionalAmountOf(shown, language) : null;
  if (shownSize === undefined || (strategy === "Resting" && limitPrice === null)) {
    return "hedgeRestingInvalid";
  }
  return {
    Strategy: strategy,
    DurationInMinutes: minutes,
    LimitPrice: limitPrice,
    ParticipationRate: participationRate,
    ShownSize: shownSize,
  };
}
