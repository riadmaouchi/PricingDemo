import { productsByUnderlying } from "../wire/optionProducts.generated";

export function unitsOf(underlyingSymbol: string, contracts: number): number {
  return contracts * (productsByUnderlying[underlyingSymbol]?.contractMultiplier ?? 1);
}
