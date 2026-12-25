import { tradingSessionsByUnderlying } from "../wire/tradingSessions.generated";
import { instantOf } from "./expiryCalendar";

const longestClosureInDays = 7;
const millisecondsPerDay = 86_400_000;

function isWeekend(date: string): boolean {
  const weekday = new Date(`${date}T00:00:00Z`).getUTCDay();
  return weekday === 0 || weekday === 6;
}

function localDateAt(instant: number, timeZone: string): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone }).format(instant);
}

function dateAfter(date: string, days: number): string {
  return new Date(Date.parse(`${date}T00:00:00Z`) + days * millisecondsPerDay).toISOString().slice(0, 10);
}

export function nextOpeningOf(underlyingSymbol: string, nowUnixMilliseconds: number): number | null {
  const session = tradingSessionsByUnderlying[underlyingSymbol];
  if (!session) {
    return null;
  }
  const today = localDateAt(nowUnixMilliseconds, session.timeZone);
  for (let days = 0; days <= longestClosureInDays; days++) {
    const date = dateAfter(today, days);
    if (isWeekend(date) || session.holidays.includes(date)) {
      continue;
    }
    const opensAt = instantOf(date, session.opens, session.timeZone);
    if (nowUnixMilliseconds < opensAt) {
      return opensAt;
    }
    const closes = session.shortDays.includes(date) ? session.closesOnShortDays : session.closes;
    if (nowUnixMilliseconds < instantOf(date, closes, session.timeZone)) {
      return null;
    }
  }
  return null;
}
