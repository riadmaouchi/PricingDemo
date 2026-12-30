import { type ExpiryCountdown, expiryCountdownOf } from "@pricing/desk-kit/chains/expiryCalendar";
import type { DeskPosition, ProfitAndLossExplain } from "./positionMarks";

export const explainedParts = ["delta", "gamma", "vega", "theta", "marks", "unexplained"] as const;
export type ExplainedPart = (typeof explainedParts)[number] | "total";

export type WaterfallStep<Part extends string = ExplainedPart> = {
  part: Part;
  from: number;
  to: number;
  leftPercent: number;
  widthPercent: number;
};

export function waterfallOf(explain: ProfitAndLossExplain): WaterfallStep[] {
  return waterfallThrough(explainedParts, explain);
}

export function waterfallThrough<Part extends string>(
  parts: readonly Part[],
  explain: Readonly<Record<Part | "total", number>>,
): WaterfallStep<Part | "total">[] {
  let running = 0;
  const steps: { part: Part | "total"; from: number; to: number }[] = parts.map((part) => {
    const from = running;
    running += explain[part];
    return { part, from, to: running };
  });
  steps.push({ part: "total", from: 0, to: explain.total });
  const ends = steps.flatMap((step) => [step.from, step.to]);
  const lowest = Math.min(0, ...ends);
  const span = Math.max(0, ...ends) - lowest;
  const percentOf = (value: number) => (span === 0 ? 0 : ((value - lowest) / span) * 100);
  return steps.map((step) => ({
    ...step,
    leftPercent: percentOf(Math.min(step.from, step.to)),
    widthPercent: percentOf(Math.max(step.from, step.to)) - percentOf(Math.min(step.from, step.to)),
  }));
}

export type BookExpiry = {
  expiryDate: string;
  countdown: ExpiryCountdown;
  underlyings: string[];
  openPositions: number;
  contracts: number;
};

export function bookExpiriesOf(positions: readonly DeskPosition[], nowUnixMilliseconds: number): BookExpiry[] {
  const byExpiry = new Map<string, BookExpiry>();
  for (const position of positions) {
    const countdown = expiryCountdownOf(position.underlyingSymbol, position.expiryDate, nowUnixMilliseconds);
    if (position.netQuantity === 0 || countdown.kind === "expired") {
      continue;
    }
    const expiry = byExpiry.get(position.expiryDate) ?? {
      expiryDate: position.expiryDate,
      countdown,
      underlyings: [],
      openPositions: 0,
      contracts: 0,
    };
    if (!expiry.underlyings.includes(position.underlyingSymbol)) {
      expiry.underlyings = [...expiry.underlyings, position.underlyingSymbol].sort((left, right) =>
        left.localeCompare(right),
      );
    }
    expiry.openPositions += 1;
    expiry.contracts += Math.abs(position.netQuantity);
    byExpiry.set(position.expiryDate, expiry);
  }
  return [...byExpiry.values()].sort((left, right) => left.expiryDate.localeCompare(right.expiryDate));
}
