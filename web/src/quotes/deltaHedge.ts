export type DeltaHedge = { side: "Buy" | "Sell"; units: number; dollars: number };

export const smallestHedgeInDollars = 100;

export function deltaHedgeOf(dollarDelta: number, spot: number | null): DeltaHedge | null {
  if (!Number.isFinite(dollarDelta) || Math.abs(dollarDelta) < smallestHedgeInDollars || spot === null || !(spot > 0)) {
    return null;
  }
  return {
    side: dollarDelta > 0 ? "Sell" : "Buy",
    units: Math.abs(dollarDelta) / spot,
    dollars: Math.abs(dollarDelta),
  };
}

export function hedgeUnitsOf(units: number): string {
  return (Math.round(units * 1e6) / 1e6).toString();
}
