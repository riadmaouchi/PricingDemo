import { type PayoffLeg, payoffAtExpiry } from "./payoff";
import type { StrategyKind } from "./strategies";

const below = 90;
const at = 100;
const above = 110;
const lowestSpot = 70;
const highestSpot = 130;
const samples = 61;

function leg(strike: number, right: PayoffLeg["right"], ratio: number, direction: PayoffLeg["direction"]): PayoffLeg {
  return { strike, right, ratio, direction };
}

export function presetLegsOf(kind: StrategyKind, right: PayoffLeg["right"]): PayoffLeg[] | null {
  switch (kind) {
    case "Option":
      return [leg(at, right, 1, "Buy")];
    case "CallSpread":
      return [leg(at, "Call", 1, "Buy"), leg(above, "Call", 1, "Sell")];
    case "PutSpread":
      return [leg(at, "Put", 1, "Buy"), leg(below, "Put", 1, "Sell")];
    case "Straddle":
      return [leg(at, "Call", 1, "Buy"), leg(at, "Put", 1, "Buy")];
    case "Strangle":
      return [leg(below, "Put", 1, "Buy"), leg(above, "Call", 1, "Buy")];
    case "Butterfly":
      return [leg(below, right, 1, "Buy"), leg(at, right, 2, "Sell"), leg(above, right, 1, "Buy")];
    case "Calendar":
      return null;
  }
}

export function presetPictureOf(kind: StrategyKind, right: PayoffLeg["right"], width: number, height: number): string {
  const legs = presetLegsOf(kind, right);
  return legs === null ? "" : pictureOfLegs(legs, width, height);
}

export function positionPictureOf(
  right: PayoffLeg["right"],
  direction: PayoffLeg["direction"],
  width: number,
  height: number,
): string {
  return pictureOfLegs([leg(at, right, 1, direction)], width, height);
}

function pictureOfLegs(legs: readonly PayoffLeg[], width: number, height: number): string {
  const spots = Array.from(
    { length: samples },
    (_, index) => lowestSpot + ((highestSpot - lowestSpot) * index) / (samples - 1),
  );
  const payoffs = spots.map((spot) => payoffAtExpiry(legs, 0, 1, spot));
  const lowest = Math.min(...payoffs);
  const range = Math.max(...payoffs) - lowest;
  const margin = 1;
  return payoffs
    .map((payoff, index) => {
      const x = (index * width) / (samples - 1);
      const y = range === 0 ? height / 2 : margin + (1 - (payoff - lowest) / range) * (height - 2 * margin);
      return `${index === 0 ? "M" : "L"}${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(" ");
}
