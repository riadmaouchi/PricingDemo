import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import type { MarkedLine } from "./portfolioMarks";

export type ExpiryStop = { expiryDate: string; daysLeft: number; positions: number; value: number | null };

const millisecondsPerDay = 86_400_000;

export function expiryTimelineOf(lines: readonly MarkedLine[], nowUnixMilliseconds: number): ExpiryStop[] {
  const stops = new Map<string, ExpiryStop>();
  for (const line of lines) {
    const left = expiresAt(line.underlyingSymbol, line.expiryDate) - nowUnixMilliseconds;
    if (line.isExpired || !(left > 0)) {
      continue;
    }
    const stop = stops.get(line.expiryDate) ?? {
      expiryDate: line.expiryDate,
      daysLeft: Math.ceil(left / millisecondsPerDay),
      positions: 0,
      value: 0,
    };
    stops.set(line.expiryDate, {
      ...stop,
      positions: stop.positions + 1,
      value: stop.value === null || line.value === null ? null : stop.value + line.value,
    });
  }
  return [...stops.values()].sort((left, right) => left.expiryDate.localeCompare(right.expiryDate));
}
