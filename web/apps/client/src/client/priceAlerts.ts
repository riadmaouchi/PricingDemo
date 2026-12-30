export const priceAlertDirections = ["above", "below"] as const;

export type PriceAlertDirection = (typeof priceAlertDirections)[number];

export type PriceAlert = {
  id: string;
  underlyingSymbol: string;
  direction: PriceAlertDirection;
  level: number;
  reachedAt: number | null;
};

export const priceAlertsStorageKey = "mint-client.price-alerts";

export const mostPriceAlerts = 10;

function isPriceAlert(value: unknown): value is PriceAlert {
  if (value === null || typeof value !== "object") {
    return false;
  }
  const alert = value as Partial<PriceAlert>;
  return (
    typeof alert.id === "string" &&
    typeof alert.underlyingSymbol === "string" &&
    priceAlertDirections.some((direction) => direction === alert.direction) &&
    typeof alert.level === "number" &&
    alert.level > 0 &&
    (alert.reachedAt === null || typeof alert.reachedAt === "number")
  );
}

export function readPriceAlerts(stored: string | null): PriceAlert[] {
  try {
    const read: unknown = JSON.parse(stored ?? "[]");
    return Array.isArray(read) ? read.filter(isPriceAlert).slice(0, mostPriceAlerts) : [];
  } catch {
    return [];
  }
}

export function directionTo(level: number, spot: number | null): PriceAlertDirection {
  return spot !== null && level < spot ? "below" : "above";
}

export function priceAlertsReachedBy(
  alerts: readonly PriceAlert[],
  underlyingSymbol: string,
  spot: number | null,
): PriceAlert[] {
  if (spot === null) {
    return [];
  }
  return alerts.filter(
    (alert) =>
      alert.reachedAt === null &&
      alert.underlyingSymbol === underlyingSymbol &&
      (alert.direction === "above" ? spot >= alert.level : spot <= alert.level),
  );
}

export function watchedByPriceAlerts(alerts: readonly PriceAlert[]): string[] {
  const watched = alerts.filter((alert) => alert.reachedAt === null).map((alert) => alert.underlyingSymbol);
  return [...new Set(watched)].sort((left, right) => left.localeCompare(right));
}
