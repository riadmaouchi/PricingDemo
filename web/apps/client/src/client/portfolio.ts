import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { expiresAt } from "@pricing/desk-kit/chains/expiryCalendar";
import type { OwnRequest, OwnRequestLeg } from "./OwnTrades";

export type PortfolioLine = Omit<OwnRequestLeg, "ratio" | "direction"> & { netContracts: number; isExpired: boolean };

export type Portfolio = { lines: PortfolioLine[]; netPremiumPaid: number; trades: number };

const signOfLeg = (request: OwnRequest, leg: OwnRequestLeg) =>
  (request.tradeSide === "Sell" ? -1 : 1) * (leg.direction === "Sell" ? -1 : 1);

export function tradedUnitsOf(request: OwnRequest): number {
  return unitsOf(request.underlyingSymbol, request.quantity);
}

export function portfolioOf(requests: readonly OwnRequest[], todayIso: string): Portfolio {
  const traded = requests.filter((request) => request.outcome === "Traded" && request.tradeSide !== null);
  const byOption = new Map<string, PortfolioLine>();
  for (const request of traded) {
    for (const leg of request.legs) {
      const held = byOption.get(leg.optionId) ?? {
        optionId: leg.optionId,
        underlyingSymbol: leg.underlyingSymbol,
        expiryDate: leg.expiryDate,
        strike: leg.strike,
        right: leg.right,
        netContracts: 0,
        isExpired: leg.expiryDate < todayIso,
      };
      byOption.set(leg.optionId, {
        ...held,
        netContracts: held.netContracts + signOfLeg(request, leg) * leg.ratio * request.quantity,
      });
    }
  }
  const lines = [...byOption.values()]
    .filter((line) => Math.abs(line.netContracts) > 1e-9)
    .sort(
      (left, right) =>
        Number(left.isExpired) - Number(right.isExpired) ||
        left.expiryDate.localeCompare(right.expiryDate) ||
        left.underlyingSymbol.localeCompare(right.underlyingSymbol) ||
        left.strike - right.strike ||
        left.right.localeCompare(right.right),
    );
  const netPremiumPaid = traded.reduce(
    (total, request) =>
      total + (request.tradeSide === "Sell" ? -1 : 1) * (request.tradePrice ?? 0) * tradedUnitsOf(request),
    0,
  );
  return { lines, netPremiumPaid, trades: traded.length };
}

export type ChainNearExpiry = { underlyingSymbol: string; expiryDate: string; hoursLeft: number; positions: number };

const nearExpiryWithinMilliseconds = 24 * 3_600_000;

export function chainsNearExpiryOf(portfolio: Portfolio, nowUnixMilliseconds: number): ChainNearExpiry[] {
  const chains = new Map<string, ChainNearExpiry>();
  for (const line of portfolio.lines) {
    const left = expiresAt(line.underlyingSymbol, line.expiryDate) - nowUnixMilliseconds;
    if (line.isExpired || !(left > 0 && left <= nearExpiryWithinMilliseconds)) {
      continue;
    }
    const key = `${line.underlyingSymbol}|${line.expiryDate}`;
    const chain = chains.get(key) ?? {
      underlyingSymbol: line.underlyingSymbol,
      expiryDate: line.expiryDate,
      hoursLeft: Math.max(1, Math.ceil(left / 3_600_000)),
      positions: 0,
    };
    chains.set(key, { ...chain, positions: chain.positions + 1 });
  }
  return [...chains.values()].sort(
    (left, right) =>
      left.expiryDate.localeCompare(right.expiryDate) || left.underlyingSymbol.localeCompare(right.underlyingSymbol),
  );
}
