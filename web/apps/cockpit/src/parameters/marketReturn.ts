import type {
  DeskVolatilityMarks,
  PricingParametersChange,
  UnderlyingPricingParameters,
} from "../chains/pricingParameters";

export const allPricingParametersPath = "/api/pricing-parameters/underlying-pricing-parameters";

export const allPricingParametersQueryKey = ["pricing-parameters", "all"] as const;

export function isOnTheMarket(parameters: UnderlyingPricingParameters): boolean {
  return !parameters.forcesVolatility && !parameters.forcesCarry;
}

export function areMarksNeutral(marks: DeskVolatilityMarks): boolean {
  return marks.AtTheMoneyShift === 0 && marks.SkewShift === 0;
}

export function backToTheMarketOf(parameters: UnderlyingPricingParameters, reason: string): PricingParametersChange {
  return {
    volatility: parameters.volatility,
    riskFreeRate: parameters.riskFreeRate,
    dividendYield: parameters.dividendYield,
    expectedVersion: parameters.version,
    forcesVolatility: false,
    forcesCarry: false,
    reason: reason.trim() === "" ? null : reason.trim(),
  };
}

export function bySymbol(parameters: readonly UnderlyingPricingParameters[]): UnderlyingPricingParameters[] {
  return [...parameters].sort((left, right) => left.underlyingSymbol.localeCompare(right.underlyingSymbol));
}
