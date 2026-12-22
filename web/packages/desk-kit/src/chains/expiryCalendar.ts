const millisecondsPerDay = 86_400_000;

function expiryCutoffOf(expiryDate: string): number {
  return Date.parse(`${expiryDate}T08:00:00Z`);
}

export function daysToExpiry(expiryDate: string, nowUnixMilliseconds: number): number {
  return Math.max(0, Math.ceil((expiryCutoffOf(expiryDate) - nowUnixMilliseconds) / millisecondsPerDay));
}

export function isStillTrading(expiryDate: string, nowUnixMilliseconds: number): boolean {
  return nowUnixMilliseconds < expiryCutoffOf(expiryDate);
}

const expiryCutoffHoursUtc = 8;

export function lastExpiredDateAt(nowUnixMilliseconds: number): string {
  return new Date(nowUnixMilliseconds - expiryCutoffHoursUtc * 3_600_000).toISOString().slice(0, 10);
}

export type ExpiryCountdown = { kind: "expired" } | { kind: "today" } | { kind: "days"; days: number };

export function expiryCountdownOf(expiryDate: string, nowUnixMilliseconds: number): ExpiryCountdown {
  if (!isStillTrading(expiryDate, nowUnixMilliseconds)) {
    return { kind: "expired" };
  }
  return expiryDate === new Date(nowUnixMilliseconds).toISOString().slice(0, 10)
    ? { kind: "today" }
    : { kind: "days", days: daysToExpiry(expiryDate, nowUnixMilliseconds) };
}

export function tradingAndExpired(
  expiries: readonly string[],
  nowUnixMilliseconds: number,
): { trading: string[]; expired: string[] } {
  return {
    trading: expiries.filter((expiryDate) => isStillTrading(expiryDate, nowUnixMilliseconds)),
    expired: expiries.filter((expiryDate) => !isStillTrading(expiryDate, nowUnixMilliseconds)),
  };
}

export function nearestTradingExpiry(expiries: readonly string[], nowUnixMilliseconds: number): string | undefined {
  return expiries.find((expiryDate) => isStillTrading(expiryDate, nowUnixMilliseconds)) ?? expiries[0];
}

const frenchExpiryFormatter = new Intl.DateTimeFormat("fr-FR", {
  day: "2-digit",
  month: "short",
  year: "2-digit",
  timeZone: "UTC",
});

export function describeExpiry(expiryDate: string, formatter: Intl.DateTimeFormat = frenchExpiryFormatter): string {
  return formatter.format(new Date(`${expiryDate}T00:00:00Z`));
}
