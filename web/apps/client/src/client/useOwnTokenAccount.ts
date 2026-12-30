import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";
import type { OwnTokenAccountReading } from "./OwnTokenAccount";

export const ownTokenAccountPath = "/api/token-ledger/accounts/mine";
const refreshInMilliseconds = 15_000;

export function useOwnTokenAccount() {
  return useQuery({
    queryKey: ["own-token-account"],
    queryFn: () => readFromGateway<OwnTokenAccountReading>(ownTokenAccountPath),
    refetchInterval: refreshInMilliseconds,
  });
}
