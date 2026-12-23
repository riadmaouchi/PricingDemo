import { readFromGateway, replaceOnGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

export const seenGuidesPath = "/bff/seen-guides";
export const firstVisitGuide = "client-first-visit";
export const firstVisitSteps = ["expiry", "price", "ticket"] as const;
export type FirstVisitStep = (typeof firstVisitSteps)[number];

export type SeenGuidesGateway = {
  read: () => Promise<string[]>;
  markSeen: (guide: string) => Promise<void>;
};

export const seenGuidesOnTheGateway: SeenGuidesGateway = {
  read: () => readFromGateway<string[]>(seenGuidesPath),
  markSeen: (guide) => replaceOnGateway(seenGuidesPath, { guide }),
};

export function nextStepOf(step: FirstVisitStep): FirstVisitStep | null {
  return firstVisitSteps[firstVisitSteps.indexOf(step) + 1] ?? null;
}

export function useFirstVisitGuide(gateway: SeenGuidesGateway = seenGuidesOnTheGateway) {
  const queries = useQueryClient();
  const seen = useQuery({ queryKey: ["seen-guides"], queryFn: gateway.read, staleTime: Number.POSITIVE_INFINITY });
  const markSeen = useMutation({
    mutationFn: () => gateway.markSeen(firstVisitGuide),
    onMutate: () => queries.setQueryData<string[]>(["seen-guides"], (current) => [...(current ?? []), firstVisitGuide]),
  });
  return {
    isShown: seen.isSuccess && !seen.data.includes(firstVisitGuide),
    dismiss: () => markSeen.mutate(),
  };
}
