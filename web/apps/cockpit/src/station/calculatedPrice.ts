import type { OptionSideValues } from "@pricing/desk-kit/chains/strikeRows";

export type CalculatedPrice = {
  fair: number;
  volatility: number;
  bid: number | null;
  ask: number;
  tickSize: number;
};

const firstFiniteOf = (preferred: number, otherwise: number) => (Number.isFinite(preferred) ? preferred : otherwise);

const withoutBinaryNoise = (price: number) => Number(price.toPrecision(12));

export function calculatedPriceOf(values: OptionSideValues, halfSpreadInTicks: number): CalculatedPrice | null {
  const fair = firstFiniteOf(values.DeskFairValue, values.TheoreticalValue);
  const tickSize = values.TickSize;
  if (!(fair >= 0) || !(tickSize > 0)) {
    return null;
  }
  const fairInTicks = Math.round(fair / tickSize);
  const bidInTicks = fairInTicks - halfSpreadInTicks;
  return {
    fair,
    volatility: firstFiniteOf(values.DeskVolatility, values.ModelVolatility),
    bid: bidInTicks > 0 ? withoutBinaryNoise(bidInTicks * tickSize) : null,
    ask: withoutBinaryNoise((fairInTicks + halfSpreadInTicks) * tickSize),
    tickSize,
  };
}
