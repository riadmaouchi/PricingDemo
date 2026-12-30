export type PayoffLeg = {
  strike: number;
  right: "Call" | "Put";
  ratio: number;
  direction: "Buy" | "Sell";
};

export type PayoffSummary = {
  maxGain: number | null;
  maxLoss: number | null;
  breakevens: number[];
};

const signOf = (leg: PayoffLeg) => (leg.direction === "Buy" ? 1 : -1);

function legValueAtExpiry(leg: PayoffLeg, spot: number): number {
  const intrinsic = leg.right === "Call" ? Math.max(spot - leg.strike, 0) : Math.max(leg.strike - spot, 0);
  return signOf(leg) * leg.ratio * intrinsic;
}

export function payoffAtExpiry(
  legs: readonly PayoffLeg[],
  premiumPerPackage: number,
  quantity: number,
  spot: number,
): number {
  return quantity * (legs.reduce((sum, leg) => sum + legValueAtExpiry(leg, spot), 0) - premiumPerPackage);
}

function slopeAboveEveryStrike(legs: readonly PayoffLeg[]): number {
  return legs.filter((leg) => leg.right === "Call").reduce((sum, leg) => sum + signOf(leg) * leg.ratio, 0);
}

export function kinksOf(legs: readonly PayoffLeg[]): number[] {
  return [...new Set([0, ...legs.map((leg) => leg.strike)])].sort((left, right) => left - right);
}

export function payoffSummaryOf(
  legs: readonly PayoffLeg[],
  premiumPerPackage: number,
  quantity: number,
): PayoffSummary {
  const kinks = kinksOf(legs);
  const values = kinks.map((spot) => payoffAtExpiry(legs, premiumPerPackage, quantity, spot));
  const slope = slopeAboveEveryStrike(legs) * quantity;
  const breakevens: number[] = [];
  for (let index = 0; index < kinks.length - 1; index += 1) {
    const [from, to] = [values[index] ?? 0, values[index + 1] ?? 0];
    if (from === 0) {
      breakevens.push(kinks[index] ?? 0);
    } else if (Math.sign(from) !== Math.sign(to) && to !== 0) {
      const [left, right] = [kinks[index] ?? 0, kinks[index + 1] ?? 0];
      breakevens.push(left + ((right - left) * from) / (from - to));
    }
  }
  const lastSpot = kinks.at(-1) ?? 0;
  const lastValue = values.at(-1) ?? 0;
  if (lastValue === 0) {
    breakevens.push(lastSpot);
  } else if (slope !== 0 && Math.sign(slope) !== Math.sign(lastValue)) {
    breakevens.push(lastSpot - lastValue / slope);
  }
  const highest = Math.max(...values);
  const lowest = Math.min(...values);
  return {
    maxGain: slope > 0 ? null : highest,
    maxLoss: slope < 0 ? null : Math.min(lowest, 0),
    breakevens: [...new Set(breakevens.map((spot) => Math.round(spot * 100) / 100))],
  };
}

const roomBesideABreakeven = 0.05;

export function spotRangeOf(legs: readonly PayoffLeg[], breakevens: readonly number[] = []): [number, number] {
  const strikes = legs.map((leg) => leg.strike);
  const [lowest, highest] = [Math.min(...strikes), Math.max(...strikes)];
  const margin = Math.max((highest - lowest) * 0.6, highest * 0.15);
  return [
    Math.max(0, Math.min(lowest - margin, ...breakevens.map((spot) => spot * (1 - roomBesideABreakeven)))),
    Math.max(highest + margin, ...breakevens.map((spot) => spot * (1 + roomBesideABreakeven))),
  ];
}
