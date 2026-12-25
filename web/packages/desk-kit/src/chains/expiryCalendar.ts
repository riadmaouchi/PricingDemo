import { productOfUnnamedUnderlyings, productsByUnderlying } from "../wire/optionProducts.generated";

const millisecondsPerDay = 86_400_000;
const expiryInstants = new Map<string, number>();

function offsetFromUniversalTimeAt(instant: number, timeZone: string): string {
  const offset = new Intl.DateTimeFormat("en-US", { timeZone, timeZoneName: "longOffset" })
    .formatToParts(instant)
    .find((part) => part.type === "timeZoneName")?.value;
  return offset?.replace("GMT", "") || "Z";
}

export function instantOf(localDate: string, localTime: string, timeZone: string): number {
  const local = `${localDate}T${localTime}:00`;
  const asUniversalTime = Date.parse(`${local}Z`);
  return Number.isNaN(asUniversalTime)
    ? asUniversalTime
    : Date.parse(`${local}${offsetFromUniversalTimeAt(asUniversalTime, timeZone)}`);
}

export function hasTradingHours(underlyingSymbol: string): boolean {
  return productsByUnderlying[underlyingSymbol]?.shortDays !== undefined;
}

export function expiresAt(underlyingSymbol: string, expiryDate: string): number {
  const key = `${underlyingSymbol}|${expiryDate}`;
  const known = expiryInstants.get(key);
  if (known !== undefined) {
    return known;
  }
  const product = productsByUnderlying[underlyingSymbol] ?? productOfUnnamedUnderlyings;
  const isShortDay = product.shortDays?.includes(expiryDate);
  const expiryTime = (isShortDay && product.expiryTimeOnShortDays) || product.expiryTime;
  const instant = instantOf(expiryDate, expiryTime, product.timeZone);
  expiryInstants.set(key, instant);
  return instant;
}

export function expiryTimeOf(underlyingSymbol: string, expiryDate: string): string {
  return new Date(expiresAt(underlyingSymbol, expiryDate)).toISOString().slice(11, 16);
}

export function daysToExpiry(underlyingSymbol: string, expiryDate: string, nowUnixMilliseconds: number): number {
  return Math.max(0, Math.ceil((expiresAt(underlyingSymbol, expiryDate) - nowUnixMilliseconds) / millisecondsPerDay));
}

export function isStillTrading(underlyingSymbol: string, expiryDate: string, nowUnixMilliseconds: number): boolean {
  return nowUnixMilliseconds < expiresAt(underlyingSymbol, expiryDate);
}

export type ExpiryCountdown = { kind: "expired" } | { kind: "today" } | { kind: "days"; days: number };

export function expiryCountdownOf(
  underlyingSymbol: string,
  expiryDate: string,
  nowUnixMilliseconds: number,
): ExpiryCountdown {
  if (!isStillTrading(underlyingSymbol, expiryDate, nowUnixMilliseconds)) {
    return { kind: "expired" };
  }
  return expiryDate === new Date(nowUnixMilliseconds).toISOString().slice(0, 10)
    ? { kind: "today" }
    : { kind: "days", days: daysToExpiry(underlyingSymbol, expiryDate, nowUnixMilliseconds) };
}

export function tradingAndExpired(
  underlyingSymbol: string,
  expiries: readonly string[],
  nowUnixMilliseconds: number,
): { trading: string[]; expired: string[] } {
  return {
    trading: expiries.filter((expiryDate) => isStillTrading(underlyingSymbol, expiryDate, nowUnixMilliseconds)),
    expired: expiries.filter((expiryDate) => !isStillTrading(underlyingSymbol, expiryDate, nowUnixMilliseconds)),
  };
}

export function nearestTradingExpiry(
  underlyingSymbol: string,
  expiries: readonly string[],
  nowUnixMilliseconds: number,
): string | undefined {
  return (
    expiries.find((expiryDate) => isStillTrading(underlyingSymbol, expiryDate, nowUnixMilliseconds)) ?? expiries[0]
  );
}

export function describeExpiry(expiryDate: string, formatter: Intl.DateTimeFormat): string {
  return formatter.format(new Date(`${expiryDate}T00:00:00Z`));
}
