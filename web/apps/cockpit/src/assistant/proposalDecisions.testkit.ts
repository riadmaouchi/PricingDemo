import type { AssistantProposal } from "./proposalDecisions";

export function proposal(overrides: Partial<AssistantProposal> = {}): AssistantProposal {
  return {
    id: "proposal-1",
    action: "PullPrice",
    requestId: "request-1",
    value: null,
    why: "The spot of two venues disagrees.",
    status: "Waiting",
    ranAlone: false,
    proposedAt: "2026-12-03T10:00:00Z",
    expiresAt: "2026-12-03T10:00:30Z",
    ...overrides,
  };
}
