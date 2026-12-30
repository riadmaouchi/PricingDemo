import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";
import { type DeskPosition, deskPositionsPath } from "./positionMarks";

export const positionsRefreshInMilliseconds = 3_000;

export function useDeskPositions() {
  return useQuery({
    queryKey: ["desk-positions"],
    queryFn: () => readFromGateway<DeskPosition[]>(deskPositionsPath()),
    refetchInterval: positionsRefreshInMilliseconds,
  });
}
