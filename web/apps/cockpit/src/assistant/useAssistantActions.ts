import { readFromGateway, replaceOnGateway, submitToGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { SentSetting } from "./chosenSettings";
import { type AssistantActionsRead, nextReadIn } from "./proposalDecisions";
import { assistantPath } from "./useAssistantStatus";

const actionsPath = `${assistantPath}/actions`;
const assistantActionsKey = ["assistant-actions"];

export type AssistantActions = ReturnType<typeof useAssistantActions>;

export function useAssistantActions(isAnswering: boolean) {
  const queryClient = useQueryClient();
  const read = useQuery({
    queryKey: assistantActionsKey,
    queryFn: () => readFromGateway<AssistantActionsRead>(actionsPath),
    retry: false,
    refetchInterval: ({ state: { data } }) => nextReadIn(data, isAnswering),
  });
  const readAgain = () => queryClient.invalidateQueries({ queryKey: assistantActionsKey });
  const decision = useMutation({
    mutationFn: ({ id, decided }: { id: string; decided: "approval" | "rejection" }) =>
      submitToGateway(`${actionsPath}/${id}/${decided}`, {}),
    onSettled: readAgain,
  });
  const switching = useMutation({
    mutationFn: (isSwitchedOff: boolean) => replaceOnGateway(`${actionsPath}/switch`, { isSwitchedOff }),
    onSettled: readAgain,
  });
  const choosing = useMutation({
    mutationFn: (settings: SentSetting[]) => replaceOnGateway(`${actionsPath}/settings`, { settings }),
    onSettled: readAgain,
  });

  return {
    offered: read.data?.offeredActions ?? [],
    isSwitchedOff: read.data?.isSwitchedOff ?? false,
    settings: read.data?.settings ?? [],
    proposals: read.data?.proposals ?? [],
    isDeciding: decision.isPending,
    hasFailed: decision.isError || switching.isError,
    approve: (id: string) => decision.mutate({ id, decided: "approval" }),
    reject: (id: string) => decision.mutate({ id, decided: "rejection" }),
    isChoosing: choosing.isPending,
    hasRefusedSettings: choosing.isError,
    choose: (settings: SentSetting[], onChosen: () => void) => choosing.mutate(settings, { onSuccess: onChosen }),
    switchActions: (isSwitchedOff: boolean) => switching.mutate(isSwitchedOff),
  };
}
