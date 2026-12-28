import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";

export type ClientProfitLine = {
  clientId: string;
  trades: number;
  measuredTrades: number;
  marginAtTrade: number;
  marketMove: number;
  tradedDollarDelta: number;
};

export type ProfitRow = {
  name: string;
  trades: number;
  measuredTrades: number;
  margin: number;
  marketMove: number;
  hedgeCost: number;
  profit: number;
  breakEvenSpreadFactor: number | null;
};

export type TierProfit = { tier: string | null; total: ProfitRow; clients: ProfitRow[] };

export const profitPeriodsInDays = [1, 7, 30] as const;

export const defaultHedgeCostInBasisPoints = 5;

export const highestHedgeCostInBasisPoints = 100;

export const fewestTradesForASpread = 20;

const dayInMilliseconds = 86_400_000;

export function clientProfitsBetweenPath(start: number, end: number): string {
  const from = new Date(start).toISOString();
  const before = new Date(end).toISOString();
  return `/api/request-history/client-profits?settledFrom=${encodeURIComponent(from)}&settledBefore=${encodeURIComponent(before)}`;
}

export function clientProfitsPath(now: number, days: number): string {
  return clientProfitsBetweenPath(now - days * dayInMilliseconds, now);
}

export function readClientProfits(now: number, days: number): Promise<ClientProfitLine[]> {
  return readFromGateway<ClientProfitLine[]>(clientProfitsPath(now, days));
}

function profitRowOf(name: string, lines: readonly ClientProfitLine[], hedgeCostInBasisPoints: number): ProfitRow {
  const sumOf = (amountOf: (line: ClientProfitLine) => number) =>
    lines.reduce((total, line) => total + amountOf(line), 0);
  const margin = sumOf((line) => line.marginAtTrade);
  const marketMove = sumOf((line) => line.marketMove);
  const hedgeCost = (sumOf((line) => line.tradedDollarDelta) * hedgeCostInBasisPoints) / 10_000;
  const measuredTrades = sumOf((line) => line.measuredTrades);
  return {
    name,
    trades: sumOf((line) => line.trades),
    measuredTrades,
    margin,
    marketMove,
    hedgeCost,
    profit: margin + marketMove - hedgeCost,
    breakEvenSpreadFactor:
      measuredTrades >= fewestTradesForASpread && margin > 0 ? Math.max(0, (hedgeCost - marketMove) / margin) : null,
  };
}

export function profitByTierOf(
  lines: readonly ClientProfitLine[],
  tierByClient: ReadonlyMap<string, string>,
  hedgeCostInBasisPoints: number,
): TierProfit[] {
  const linesByTier = Map.groupBy(lines, (line) => tierByClient.get(line.clientId) ?? null);
  return [...linesByTier]
    .map(([tier, ofTier]) => ({
      tier,
      total: profitRowOf(tier ?? "", ofTier, hedgeCostInBasisPoints),
      clients: ofTier
        .map((line) => profitRowOf(line.clientId, [line], hedgeCostInBasisPoints))
        .toSorted((left, right) => left.profit - right.profit),
    }))
    .toSorted((left, right) => left.total.profit - right.total.profit);
}
