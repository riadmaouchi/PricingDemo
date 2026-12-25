import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import { invokeOnOptionChainHub, optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import type * as Wire from "@pricing/desk-kit/wire/deskWire.generated";

export type VolatilityTermStructure = Wire.VolatilityTermStructureMessage;

export async function describeTermStructure(underlyingSymbol: string): Promise<VolatilityTermStructure | null> {
  return invokeOnOptionChainHub(
    await optionChainConnection.connected(),
    "DescribeVolatilityTermStructure",
    underlyingSymbol,
  );
}

const daysPerYear = 365;

export function daysOf(yearsToExpiry: number): number {
  return Math.max(0, Math.round(yearsToExpiry * daysPerYear));
}

export function termCurveOf(
  points: readonly { YearsToExpiry: number; AtTheMoneyVolatility: number }[],
  width: number,
  height: number,
): string {
  if (points.length < 2) {
    return "";
  }
  const years = points.map((point) => point.YearsToExpiry);
  const volatilities = points.map((point) => point.AtTheMoneyVolatility);
  const [shortest, longest] = [Math.min(...years), Math.max(...years)];
  const [lowest, highest] = [Math.min(...volatilities), Math.max(...volatilities)];
  const x = (value: number) => (longest === shortest ? 0 : ((value - shortest) / (longest - shortest)) * width);
  const y = (value: number) =>
    highest === lowest ? height / 2 : height - ((value - lowest) / (highest - lowest)) * height;
  return points
    .map(
      (point, index) =>
        `${index === 0 ? "M" : "L"}${x(point.YearsToExpiry).toFixed(1)},${y(point.AtTheMoneyVolatility).toFixed(1)}`,
    )
    .join(" ");
}

const millisecondsPerYear = daysPerYear * 24 * 60 * 60 * 1000;
const halfADayInYears = 0.5 / daysPerYear;

export function yearsToExpiryOf(underlyingSymbol: string, expiryDate: string, atUnixMilliseconds: number): number {
  return (expiresAt(underlyingSymbol, expiryDate) - atUnixMilliseconds) / millisecondsPerYear;
}

export function expiryOfTermPoint(
  underlyingSymbol: string,
  yearsToExpiry: number,
  comparedAtUnixMilliseconds: number,
  expiries: readonly string[],
): string | null {
  let nearest: { expiryDate: string; gap: number } | null = null;
  for (const expiryDate of expiries) {
    const gap = Math.abs(yearsToExpiryOf(underlyingSymbol, expiryDate, comparedAtUnixMilliseconds) - yearsToExpiry);
    if (gap <= halfADayInYears && (nearest === null || gap < nearest.gap)) {
      nearest = { expiryDate, gap };
    }
  }
  return nearest?.expiryDate ?? null;
}

export function deskAtTheMoneyOf(marketAtTheMoney: number, atTheMoneyShiftInPoints: number): number {
  return marketAtTheMoney + atTheMoneyShiftInPoints / 100;
}
