import { useQuery } from "@tanstack/react-query";
import { isStillTrading } from "../chains/expiryCalendar";
import { readFromGateway } from "../gateway/gatewayRequests";
import { useDeskClock } from "../shell/deskClock";
import type * as Wire from "../wire/instrumentsApi.generated";
import type { QuotedOptionRequest } from "./quoteStreams";
import type { LaterExpiryOption } from "./strategies";

export type ListedContract = Pick<Wire.OptionContractDescription, "optionId" | "right" | "strike" | "expiryDate">;

const callRight = 0;
const putRight = 1;

export function laterExpiryOf(
  underlyingSymbol: string,
  expiries: readonly string[],
  expiryDate: string,
  nowUnixMilliseconds: number,
): string | null {
  return (
    [...expiries]
      .sort((left, right) => left.localeCompare(right))
      .find(
        (candidate) => candidate > expiryDate && isStillTrading(underlyingSymbol, candidate, nowUnixMilliseconds),
      ) ?? null
  );
}

export function sameOptionAt(
  contracts: readonly ListedContract[],
  option: QuotedOptionRequest,
): LaterExpiryOption | null {
  const right = option.right === "Call" ? callRight : putRight;
  const match = contracts.find((contract) => contract.right === right && Number(contract.strike) === option.strike);
  return match ? { optionId: match.optionId, expiryDate: match.expiryDate } : null;
}

export function useLaterExpiryOption(option: QuotedOptionRequest): LaterExpiryOption | null {
  const clock = useDeskClock();
  const isOnAChain = option.chainStrikes !== undefined;
  const expiries = useQuery({
    queryKey: ["expiries", option.underlyingSymbol],
    queryFn: () => readFromGateway<string[]>(`/api/instruments/underlyings/${option.underlyingSymbol}/expiries`),
    staleTime: 60_000,
    enabled: isOnAChain,
  });
  const laterExpiry = laterExpiryOf(option.underlyingSymbol, expiries.data ?? [], option.expiryDate, clock.now());
  const laterChain = useQuery({
    queryKey: ["option-chain-contracts", option.underlyingSymbol, laterExpiry],
    queryFn: () =>
      readFromGateway<ListedContract[]>(`/api/instruments/option-chains/${option.underlyingSymbol}/${laterExpiry}`),
    staleTime: 60_000,
    enabled: isOnAChain && laterExpiry !== null,
  });
  return laterChain.data ? sameOptionAt(laterChain.data, option) : null;
}
