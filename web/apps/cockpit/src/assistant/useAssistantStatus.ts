import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type * as Wire from "@pricing/desk-kit/wire/traderAgentApi.generated";
import { useQuery } from "@tanstack/react-query";

export const assistantPath = "/api/trader-agent/assistant";
export const assistantStatusKey = ["assistant-status"];

export type AssistantStatus = Wire.AssistantStatusResponse;

export function useAssistantStatus(isTrader: boolean): AssistantStatus | null {
  const status = useQuery({
    queryKey: assistantStatusKey,
    queryFn: () => readFromGateway<AssistantStatus>(assistantPath),
    enabled: isTrader,
    retry: false,
    staleTime: Number.POSITIVE_INFINITY,
  });
  return status.data?.isOn ? status.data : null;
}
