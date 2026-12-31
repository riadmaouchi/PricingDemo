import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type * as Wire from "@pricing/desk-kit/wire/requestHistoryApi.generated";

export type ClientMarkOutLine = Wire.ClientMarkOutResponse;

export const markOutPeriodInDays = 7;

const dayInMilliseconds = 86_400_000;

export function clientMarkOutsPath(now: number): string {
  const from = new Date(now - markOutPeriodInDays * dayInMilliseconds).toISOString();
  const before = new Date(now + dayInMilliseconds).toISOString();
  return `/api/request-history/mark-outs?settledFrom=${encodeURIComponent(from)}&settledBefore=${encodeURIComponent(before)}`;
}

export function readClientMarkOuts(now: number): Promise<ClientMarkOutLine[]> {
  return readFromGateway<ClientMarkOutLine[]>(clientMarkOutsPath(now));
}

export function markOutsOfClient(lines: readonly ClientMarkOutLine[], clientId: string): ClientMarkOutLine[] {
  return lines
    .filter((line) => line.clientId === clientId && Number.isFinite(line.deskMarkOut))
    .toSorted((left, right) => left.horizonInMilliseconds - right.horizonInMilliseconds);
}
