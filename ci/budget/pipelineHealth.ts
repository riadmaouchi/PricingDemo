import { groupOf } from "./stageBudget.ts";

export interface JobAttempt {
  runId: number;
  attempt: number;
  name: string;
  conclusion: string;
  onMain: boolean;
}

export interface UnstableJob {
  group: string;
  runId: number;
  failedAttempts: number;
}

const passed = (attempt: JobAttempt) => attempt.conclusion === "success";
const failed = (attempt: JobAttempt) => attempt.conclusion === "failure";

function attemptsByJob(attempts: JobAttempt[]): Map<string, JobAttempt[]> {
  const byJob = new Map<string, JobAttempt[]>();
  for (const attempt of attempts) {
    const key = `${attempt.runId} ${groupOf(attempt.name)}`;
    byJob.set(key, [...(byJob.get(key) ?? []), attempt]);
  }
  return byJob;
}

export function unstableJobs(attempts: JobAttempt[]): UnstableJob[] {
  return [...attemptsByJob(attempts).values()]
    .map((jobAttempts) => [...jobAttempts].sort((left, right) => left.attempt - right.attempt))
    .flatMap((ordered) => {
      const latest = ordered.at(-1);
      return latest !== undefined && passed(latest) && ordered.some(failed) ? [{ group: groupOf(latest.name), runId: latest.runId, failedAttempts: ordered.filter(failed).length }] : [];
    })
    .sort((left, right) => left.group.localeCompare(right.group) || left.runId - right.runId);
}

export function failuresOnMain(attempts: JobAttempt[]): Map<string, number> {
  const failures = new Map<string, number>();
  for (const jobAttempts of attemptsByJob(attempts.filter((attempt) => attempt.onMain)).values()) {
    const latest = [...jobAttempts].sort((left, right) => right.attempt - left.attempt)[0];
    if (latest !== undefined && failed(latest)) {
      const group = groupOf(latest.name);
      failures.set(group, (failures.get(group) ?? 0) + 1);
    }
  }
  return new Map([...failures.entries()].sort(([left], [right]) => left.localeCompare(right)));
}

export function healthReport(unstable: UnstableJob[], mainFailures: Map<string, number>, runUrl: (runId: number) => string): string {
  const unstableLines = unstable.map((job) => `- ${job.group}: failed ${job.failedAttempts} time(s), then passed on a rerun of ${runUrl(job.runId)}`);
  const failureLines = [...mainFailures.entries()].map(([group, count]) => `- ${group}: ${count} run(s) of main ended red`);
  return [
    unstableLines.length === 0 ? "No CI job of the week passed only on a rerun." : ["CI jobs of the week that passed only on a rerun (unstable, find the cause):", ...unstableLines].join("\n"),
    failureLines.length === 0 ? "No run of main ended red this week." : ["Groups that ended red on main this week:", ...failureLines].join("\n"),
  ].join("\n\n");
}
