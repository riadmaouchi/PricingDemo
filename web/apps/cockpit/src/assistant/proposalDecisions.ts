import type * as Wire from "@pricing/desk-kit/wire/traderAgentApi.generated";

export type ProposedAction = Wire.ProposalResponse["action"];

export type AssistantProposal = Wire.ProposalResponse;

export type AssistantActionsRead = Wire.AssistantActionsResponse;

const settledShown = 5;
const whileSomethingHappens = 2_000;
const otherwise = 15_000;

export const isWaiting = (proposal: AssistantProposal) => proposal.status === "Waiting";

export function nextReadIn(read: AssistantActionsRead | undefined, isAnswering: boolean): number | false {
  if (read === undefined || read.offeredActions.length === 0) {
    return false;
  }
  return isAnswering || read.proposals.some(isWaiting) ? whileSomethingHappens : otherwise;
}

export function secondsLeft(proposal: AssistantProposal, now: number): number {
  return Math.max(0, Math.ceil((Date.parse(proposal.expiresAt) - now) / 1_000));
}

export function proposalsAt(proposals: readonly AssistantProposal[], now: number) {
  const canStillBeDecided = (proposal: AssistantProposal) => isWaiting(proposal) && secondsLeft(proposal, now) > 0;
  return {
    waiting: proposals.filter(canStillBeDecided),
    settled: proposals.filter((proposal) => !isWaiting(proposal)).slice(0, settledShown),
  };
}
