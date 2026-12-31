import { isStillTrading } from "@pricing/desk-kit/chains/expiryCalendar";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import type { OwnRequest } from "./OwnTrades";

export type StoryEnd = "traded" | "declined" | "cancelled" | "expired" | "settled";

const endsByOutcome: Record<OwnRequest["outcome"], StoryEnd> = {
  Traded: "traded",
  Rejected: "declined",
  Cancelled: "cancelled",
  Expired: "expired",
};

export function storyEndOf(request: Pick<OwnRequest, "outcome">): StoryEnd {
  return endsByOutcome[request.outcome] ?? "settled";
}

export function askAgainOf(request: OwnRequest, nowUnixMilliseconds: number): QuotedOptionRequest | null {
  const [leg, ...others] = request.legs;
  if (
    leg === undefined ||
    others.length > 0 ||
    !isStillTrading(leg.underlyingSymbol, leg.expiryDate, nowUnixMilliseconds)
  ) {
    return null;
  }
  return {
    optionId: leg.optionId,
    underlyingSymbol: leg.underlyingSymbol,
    expiryDate: leg.expiryDate,
    strike: leg.strike,
    right: leg.right === "Put" ? "Put" : "Call",
  };
}
