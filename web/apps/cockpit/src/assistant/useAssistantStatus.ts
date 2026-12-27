import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useQuery } from "@tanstack/react-query";

export const assistantPath = "/api/trader-agent/assistant";
export const assistantStatusKey = ["assistant-status"];

export type AssistantStatus = {
  isOn: boolean;
  tokensSpentToday: number;
  dailyTokens: number;
  secondsBetweenLooks?: number;
};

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
