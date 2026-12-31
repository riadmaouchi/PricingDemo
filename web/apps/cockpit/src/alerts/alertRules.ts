export const alertMeasures = ["spot", "volatility", "limit"] as const;

export type AlertMeasure = (typeof alertMeasures)[number];

export const alertDirections = ["above", "below"] as const;

export type AlertDirection = (typeof alertDirections)[number];

export type PersonalAlert = {
  id: string;
  measure: AlertMeasure;
  underlyingSymbol: string | null;
  direction: AlertDirection;
  level: number;
  reachedAt: number | null;
};

export type MarketReading = { spot: number | null; volatility: number | null };

export type DeskReadings = { markets: ReadonlyMap<string, MarketReading>; highestLimitShare: number | null };

export type VolatilityPoint = { YearsToExpiry: number; AtTheMoneyVolatility: number };

export const personalAlertsStorageKey = "pricing-desk.personal-alerts";

export const mostPersonalAlerts = 20;

const alertedMaturityInYears = 30 / 365;

function isPersonalAlert(value: unknown): value is PersonalAlert {
  if (value === null || typeof value !== "object") {
    return false;
  }
  const alert = value as Partial<PersonalAlert>;
  return (
    typeof alert.id === "string" &&
    (alertMeasures as readonly unknown[]).includes(alert.measure) &&
    (alertDirections as readonly unknown[]).includes(alert.direction) &&
    typeof alert.level === "number" &&
    (alert.measure === "limit" ? alert.underlyingSymbol === null : typeof alert.underlyingSymbol === "string") &&
    (alert.reachedAt === null || typeof alert.reachedAt === "number")
  );
}

export function readPersonalAlerts(stored: string | null): PersonalAlert[] {
  try {
    const read: unknown = JSON.parse(stored ?? "[]");
    return Array.isArray(read) ? read.filter(isPersonalAlert).slice(0, mostPersonalAlerts) : [];
  } catch {
    return [];
  }
}

export function thirtyDayVolatilityOf(points: readonly VolatilityPoint[]): number | null {
  const byMaturity = points
    .filter((point) => point.YearsToExpiry > 0 && point.AtTheMoneyVolatility > 0)
    .toSorted((left, right) => left.YearsToExpiry - right.YearsToExpiry);
  const later = byMaturity.find((point) => point.YearsToExpiry >= alertedMaturityInYears);
  const earlier = byMaturity.findLast((point) => point.YearsToExpiry < alertedMaturityInYears);
  if (!later || !earlier) {
    return (later ?? earlier)?.AtTheMoneyVolatility ?? null;
  }
  const varianceOf = (point: VolatilityPoint) => point.AtTheMoneyVolatility ** 2 * point.YearsToExpiry;
  const weight = (alertedMaturityInYears - earlier.YearsToExpiry) / (later.YearsToExpiry - earlier.YearsToExpiry);
  const variance = varianceOf(earlier) + weight * (varianceOf(later) - varianceOf(earlier));
  return Math.sqrt(variance / alertedMaturityInYears);
}

function readingOf(alert: PersonalAlert, readings: DeskReadings): number | null {
  if (alert.measure === "limit") {
    return readings.highestLimitShare;
  }
  return readings.markets.get(alert.underlyingSymbol ?? "")?.[alert.measure] ?? null;
}

export function alertsReachedBy(alerts: readonly PersonalAlert[], readings: DeskReadings): PersonalAlert[] {
  return alerts.filter((alert) => {
    const reading = readingOf(alert, readings);
    if (alert.reachedAt !== null || reading === null) {
      return false;
    }
    return alert.direction === "above" ? reading >= alert.level : reading <= alert.level;
  });
}

export function markedReached(
  alerts: readonly PersonalAlert[],
  reached: readonly PersonalAlert[],
  now: number,
): PersonalAlert[] {
  const ids = new Set(reached.map((alert) => alert.id));
  return alerts.map((alert) => (ids.has(alert.id) ? { ...alert, reachedAt: now } : alert));
}

export function watchedUnderlyingsOf(alerts: readonly PersonalAlert[]): string[] {
  const watched = alerts.flatMap((alert) =>
    alert.reachedAt === null && alert.underlyingSymbol !== null ? [alert.underlyingSymbol] : [],
  );
  return [...new Set(watched)].toSorted((left, right) => left.localeCompare(right));
}
