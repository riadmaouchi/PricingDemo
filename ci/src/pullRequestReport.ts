export interface GroupOutcome {
  group: string;
  passed: boolean;
  summary: string;
  runUrl: string;
}

export interface PullRequestComment {
  id: number;
  body: string;
}

export type ReportAction = { kind: "create"; body: string } | { kind: "update"; id: number; body: string } | { kind: "none" };

const mostCharactersPerComment = 60_000;

export const markerOf = (group: string) => `<!-- ci-group:${group} -->`;

export function commentBodyOf(outcome: GroupOutcome): string {
  const marker = markerOf(outcome.group);
  if (outcome.passed) {
    return `${marker}\n✅ **check (${outcome.group})** passes again. [Run](${outcome.runUrl})\n`;
  }
  const summary = outcome.summary.length > mostCharactersPerComment ? `${outcome.summary.slice(0, mostCharactersPerComment)}\n…` : outcome.summary;
  return `${marker}\n❌ **check (${outcome.group})** failed. [Run and reports](${outcome.runUrl})\n\n${summary.trim()}\n`;
}

export function reportActionOf(outcome: GroupOutcome, comments: readonly PullRequestComment[]): ReportAction {
  const existing = comments.find((comment) => comment.body.startsWith(markerOf(outcome.group)));
  const body = commentBodyOf(outcome);
  if (existing) {
    return existing.body === body ? { kind: "none" } : { kind: "update", id: existing.id, body };
  }
  return outcome.passed ? { kind: "none" } : { kind: "create", body };
}
