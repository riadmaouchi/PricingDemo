import type { ActionSetting } from "./chosenSettings";

export type ProposedAction =
  "PullPrice" | "ResumePrice" | "WidenSpread" | "NarrowSpread" | "ShiftVolatility" | "ChangeDeskMarks" | "HaltDesk";

export type ProposalStatus =
  "Waiting" | "Approved" | "Rejected" | "Expired" | "OutOfDate" | "Done" | "RefusedByTheDesk";

export type ProposedMarks = {
  underlyingSymbol: string;
  expiryDate: string;
  atTheMoneyShift: number;
  skewShift: number;
};

export type AssistantProposal = {
  id: string;
  action: ProposedAction;
  requestId: string | null;
  value: number | null;
  why: string;
  status: ProposalStatus;
  ranAlone: boolean;
  proposedAt: string;
  expiresAt: string;
  marks: ProposedMarks | null;
};

export type AssistantActionsRead = {
  isSwitchedOff: boolean;
  offeredActions: string[];
  settings: ActionSetting[];
  proposals: AssistantProposal[];
};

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
