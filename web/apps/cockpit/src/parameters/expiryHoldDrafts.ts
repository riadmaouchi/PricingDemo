import type { ExpiryHoldChange, ExpiryPricingHold, UnderlyingPricingParameters } from "../chains/pricingParameters";

export type ExpiryHoldDraft = { expiryDate: string; volatility: string; riskFreeRate: string; dividendYield: string };

export type ExpiryHoldRefusal = "noExpiry" | "nothingHeld" | "halfCarry" | "notANumber";

const percentOf = (typed: string): number | null | "invalid" => {
  const text = typed.trim().replace(",", ".");
  if (text === "") {
    return null;
  }
  const value = Number(text);
  return Number.isFinite(value) ? value / 100 : "invalid";
};

export function expiryHoldChangeOf(
  draft: ExpiryHoldDraft,
  parameters: UnderlyingPricingParameters,
  reason: string,
): ExpiryHoldChange | ExpiryHoldRefusal {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(draft.expiryDate)) {
    return "noExpiry";
  }
  const volatility = percentOf(draft.volatility);
  const riskFreeRate = percentOf(draft.riskFreeRate);
  const dividendYield = percentOf(draft.dividendYield);
  if (volatility === "invalid" || riskFreeRate === "invalid" || dividendYield === "invalid") {
    return "notANumber";
  }
  if ((riskFreeRate === null) !== (dividendYield === null)) {
    return "halfCarry";
  }
  if (volatility === null && riskFreeRate === null) {
    return "nothingHeld";
  }
  return {
    volatility,
    riskFreeRate,
    dividendYield,
    expectedVersion: parameters.version,
    reason: reason.trim() === "" ? null : reason.trim(),
  };
}

export function releaseOf(parameters: UnderlyingPricingParameters, reason: string): ExpiryHoldChange {
  return {
    volatility: null,
    riskFreeRate: null,
    dividendYield: null,
    expectedVersion: parameters.version,
    reason: reason.trim() === "" ? null : reason.trim(),
  };
}

export function holdsOf(parameters: UnderlyingPricingParameters): ExpiryPricingHold[] {
  return [...(parameters.expiryHolds ?? [])].sort((left, right) => left.expiryDate.localeCompare(right.expiryDate));
}
