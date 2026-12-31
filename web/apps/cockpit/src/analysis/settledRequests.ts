import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type * as Wire from "@pricing/desk-kit/wire/requestHistoryApi.generated";

export type SettledRequest = Pick<
  Wire.ArchivedRequestResponse,
  "requestId" | "clientId" | "strategyName" | "underlyingSymbol" | "quantity" | "settledAt" | "outcome"
> & {
  legs: Pick<Wire.ArchivedLegResponse, "expiryDate">[];
  markOuts: Pick<Wire.ArchivedMarkOutResponse, "horizonInMilliseconds" | "deskMarkOutPerPackage">[];
};

export type AnalysedRequest = {
  requestId: string;
  client: string;
  underlying: string;
  expiry: string;
  strategy: string;
  outcome: SettledRequest["outcome"];
  settledAt: string;
  traded: number;
  contracts: number;
  markOut: number | null;
};

export const analysisDimensions = ["client", "underlying", "expiry", "strategy", "outcome"] as const;

export type AnalysisDimension = (typeof analysisDimensions)[number];

export const analysisPeriodsInDays = [1, 7, 30] as const;

export const mostRequestsAnalysed = 500;

const dayInMilliseconds = 86_400_000;

export function settledRequestsSincePath(start: number): string {
  const from = new Date(start).toISOString();
  return `/api/request-history?settledFrom=${encodeURIComponent(from)}&limit=${mostRequestsAnalysed}`;
}

export function settledRequestsPath(now: number, days: number): string {
  return settledRequestsSincePath(now - days * dayInMilliseconds);
}

export function readSettledRequests(now: number, days: number): Promise<SettledRequest[]> {
  return readFromGateway<SettledRequest[]>(settledRequestsPath(now, days));
}

function lastMarkOutOf(request: SettledRequest): number | null {
  const last = request.markOuts.toSorted((left, right) => right.horizonInMilliseconds - left.horizonInMilliseconds)[0];
  return last ? last.deskMarkOutPerPackage * unitsOf(request.underlyingSymbol, request.quantity) : null;
}

export function analysedRequestOf(request: SettledRequest): AnalysedRequest {
  const isTraded = request.outcome === "Traded";
  return {
    requestId: request.requestId,
    client: request.clientId,
    underlying: request.underlyingSymbol,
    expiry: request.legs.map((leg) => leg.expiryDate).toSorted((left, right) => left.localeCompare(right))[0] ?? "",
    strategy: request.strategyName,
    outcome: request.outcome,
    settledAt: request.settledAt,
    traded: isTraded ? 1 : 0,
    contracts: isTraded ? request.quantity : 0,
    markOut: isTraded ? lastMarkOutOf(request) : null,
  };
}
