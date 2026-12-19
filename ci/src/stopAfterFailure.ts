export interface RunJob {
  name: string;
  status: string;
  conclusion: string | null;
}

export type StopDecision = "wait" | "cancel" | "nothing-left";

export const quickGroups: readonly string[] = ["check (static)", "check (contracts)", "check (deployment)"];

const jobsThatNeverStopTheRun: ReadonlySet<string> = new Set(["checks", "release"]);

export function stopDecisionOf(jobs: readonly RunJob[], failedGroup: string): StopDecision {
  const running = jobs.filter((job) => job.name !== failedGroup && !jobsThatNeverStopTheRun.has(job.name) && job.status !== "completed");
  if (running.length === 0) {
    return "nothing-left";
  }
  return running.some((job) => quickGroups.includes(job.name)) ? "wait" : "cancel";
}
