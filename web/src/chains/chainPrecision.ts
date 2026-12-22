const minimumPriceDecimals = 2;
const maximumPriceDecimals = 8;
const ticksReadToOneHundredth = 100;

function decimalsOfTheTick(tickSize: number): number {
  for (let decimals = minimumPriceDecimals; decimals < maximumPriceDecimals; decimals++) {
    const scaled = tickSize * 10 ** decimals;
    if (scaled >= 1 - 1e-9 && Math.abs(scaled - Math.round(scaled)) < 1e-9 * scaled) {
      return decimals;
    }
  }
  return maximumPriceDecimals;
}

export function priceDecimalsOf(tickSize: number | null | undefined): number {
  if (tickSize == null || !Number.isFinite(tickSize) || tickSize <= 0) {
    return minimumPriceDecimals;
  }
  const decimalsReadingAHundredthOfATick = Math.ceil(-Math.log10(tickSize / ticksReadToOneHundredth));
  return Math.max(minimumPriceDecimals, Math.min(decimalsOfTheTick(tickSize), decimalsReadingAHundredthOfATick));
}

const mostDecimalsShownAboveOne = 4;

export function shownPriceDecimalsOf(price: number, tickSize: number | null | undefined): number {
  const decimals = priceDecimalsOf(tickSize);
  return Math.abs(price) >= 1 ? Math.min(decimals, mostDecimalsShownAboveOne) : decimals;
}

export function forwardStepOf(strikes: readonly number[]): number {
  const sorted = [...new Set(strikes.filter((strike) => Number.isFinite(strike)))].sort(
    (first, second) => first - second,
  );
  let smallestGap = Number.POSITIVE_INFINITY;
  for (let index = 1; index < sorted.length; index++) {
    smallestGap = Math.min(smallestGap, (sorted[index] as number) - (sorted[index - 1] as number));
  }
  return Number.isFinite(smallestGap) ? smallestGap / 2 : Number.NaN;
}

export function forwardShownAgainst(forward: number, strikes: readonly number[]): number {
  if (!Number.isFinite(forward)) {
    return Number.NaN;
  }
  const step = forwardStepOf(strikes);
  return Number.isFinite(step) ? Math.round(forward / step) * step : forward;
}
