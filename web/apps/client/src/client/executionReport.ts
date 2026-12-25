import type { OwnRequest } from "./OwnTrades";
import { tradedUnitsOf } from "./portfolio";

export type ExecutionWindow = {
  days: number;
  trades: number;
  savedAgainstMid: number;
  atOrBetterThanMid: number;
};

const millisecondsPerDay = 86_400_000;
export const executionWindowsInDays = [7, 30] as const;

function savedPerPackageOf(request: OwnRequest): number | null {
  const { tradePrice, screenMidAtTrade, tradeSide } = request;
  if (
    tradePrice === null ||
    screenMidAtTrade === null ||
    screenMidAtTrade === undefined ||
    !Number.isFinite(tradePrice) ||
    !Number.isFinite(screenMidAtTrade)
  ) {
    return null;
  }
  if (tradeSide === "Buy") {
    return screenMidAtTrade - tradePrice;
  }
  return tradeSide === "Sell" ? tradePrice - screenMidAtTrade : null;
}

export function executionQualityOf(requests: readonly OwnRequest[], nowUnixMilliseconds: number): ExecutionWindow[] {
  const measured = requests.flatMap((request) => {
    const saved = request.outcome === "Traded" ? savedPerPackageOf(request) : null;
    return saved === null ? [] : [{ saved, units: tradedUnitsOf(request), settledAt: Date.parse(request.settledAt) }];
  });
  return executionWindowsInDays.map((days) => {
    const within = measured.filter(
      (trade) =>
        trade.settledAt <= nowUnixMilliseconds && nowUnixMilliseconds - trade.settledAt <= days * millisecondsPerDay,
    );
    return {
      days,
      trades: within.length,
      savedAgainstMid: within.reduce((total, trade) => total + trade.saved * trade.units, 0),
      atOrBetterThanMid: within.length === 0 ? 0 : within.filter((trade) => trade.saved >= 0).length / within.length,
    };
  });
}
