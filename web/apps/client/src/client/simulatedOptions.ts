import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import type { PortfolioLine } from "./portfolio";
import { useKeptInTheBrowser } from "./useKeptInTheBrowser";

export type SimulatedOption = Omit<PortfolioLine, "isExpired">;

export const simulatedOptionsStorageKey = "mint-client.simulated-options";

export const mostSimulatedOptions = 10;

function isSimulatedOption(value: unknown): value is SimulatedOption {
  if (value === null || typeof value !== "object") {
    return false;
  }
  const option = value as Partial<SimulatedOption>;
  return (
    typeof option.optionId === "string" &&
    typeof option.underlyingSymbol === "string" &&
    typeof option.expiryDate === "string" &&
    typeof option.strike === "number" &&
    (option.right === "Call" || option.right === "Put") &&
    typeof option.netContracts === "number" &&
    option.netContracts !== 0
  );
}

export function readSimulatedOptions(stored: string | null): SimulatedOption[] {
  try {
    const read: unknown = JSON.parse(stored ?? "[]");
    return Array.isArray(read) ? read.filter(isSimulatedOption).slice(0, mostSimulatedOptions) : [];
  } catch {
    return [];
  }
}

export function simulatedFrom(option: QuotedOptionRequest): SimulatedOption[] {
  const { optionId, underlyingSymbol, expiryDate, strike, right, side, strategy } = option;
  const contracts = (side === "Sell" ? -1 : 1) * (option.asked?.contracts ?? 1);
  const legs = strategy?.legs ?? [{ optionId, strike, right, ratio: 1, direction: "Buy" }];
  return legs.map((leg) => ({
    optionId: leg.optionId,
    underlyingSymbol,
    expiryDate,
    strike: leg.strike,
    right: leg.right,
    netContracts: (leg.direction === "Sell" ? -1 : 1) * leg.ratio * contracts,
  }));
}

export const useSimulatedOptions = () => useKeptInTheBrowser(simulatedOptionsStorageKey, readSimulatedOptions);
