import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";
import { type HandoverNote, handoverNotesPath, handoverNotesQueryKey } from "./handover";

const refreshInMilliseconds = 30_000;

export function useHandoverNotes() {
  return useQuery({
    queryKey: handoverNotesQueryKey,
    queryFn: () => readFromGateway<HandoverNote[]>(handoverNotesPath),
    refetchInterval: refreshInMilliseconds,
  });
}
