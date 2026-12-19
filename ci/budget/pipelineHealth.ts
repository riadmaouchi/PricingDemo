import { groupOf } from "./stageBudget.ts";

export interface JobAttempt {
  runId: number;
  attempt: number;
  name: string;
  conclusion: string;
  onMain: boolean;
  jobId?: number;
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

export function failedAttemptJobIds(attempts: JobAttempt[], unstable: UnstableJob[]): number[] {
  const unstableKeys = new Set(unstable.map((job) => `${job.runId} ${job.group}`));
  return attempts
    .filter((attempt) => failed(attempt) && attempt.jobId !== undefined && unstableKeys.has(`${attempt.runId} ${groupOf(attempt.name)}`))
    .map((attempt) => attempt.jobId ?? 0);
}

const ansiEscape = new RegExp(String.raw`${String.fromCodePoint(27)}\[[0-9;]*m`, "g");
const deskFailure = /FAIL\s+(?:\w+\s+)?(\S+\.test\.tsx?)\s+>\s+(.+?)\s*$/;
const dotnetFailure = /\bfailed ([A-Za-z_][\w.]*\.[A-Za-z_]\w*(?:\([^)]*\))?) \(\d/;
const nodeFailure = /✖ (.+?) \(\d+(?:\.\d+)?ms\)\s*$/;

export function failedTestsOf(log: string): string[] {
  const names = new Set<string>();
  for (const line of log.replace(ansiEscape, "").split("\n")) {
    const desk = deskFailure.exec(line);
    const dotnet = dotnetFailure.exec(line);
    const node = nodeFailure.exec(line);
    if (desk) {
      names.add(`${desk[1]} > ${desk[2]}`);
    } else if (dotnet) {
      names.add(dotnet[1]);
    } else if (node) {
      names.add(node[1]);
    }
  }
  return [...names].sort((left, right) => left.localeCompare(right));
}

const flakyTestMarker = "flaky test: ";

export const groupsRerunningTheirTests = ["quality", "concurrency", "integration", "desk"];

export function isGroupRerunningItsTests(jobName: string): boolean {
  return groupsRerunningTheirTests.includes(groupOf(jobName));
}

function flakyTestOf(line: string): string | null {
  const marker = line.indexOf(flakyTestMarker);
  if (marker < 0) {
    return null;
  }
  const afterMarker = line.slice(marker + flakyTestMarker.length);
  const separator = afterMarker.indexOf(": ");
  const test = separator < 0 ? "" : afterMarker.slice(separator + 2).trim();
  return test.length > 0 ? test : null;
}

export function rerunFlakesOf(log: string): string[] {
  const names = new Set<string>();
  for (const line of log.replace(ansiEscape, "").split("\n")) {
    const flake = flakyTestOf(line);
    if (flake !== null) {
      names.add(flake);
    }
  }
  return [...names].sort((left, right) => left.localeCompare(right));
}

export function flakyTestsReport(failedTestsPerAttempt: string[][]): string {
  const counts = new Map<string, number>();
  for (const name of failedTestsPerAttempt.flat()) {
    counts.set(name, (counts.get(name) ?? 0) + 1);
  }
  if (counts.size === 0) {
    return "No test failed and then passed on a rerun this week.";
  }
  const lines = [...counts.entries()]
    .sort(([leftName, left], [rightName, right]) => right - left || leftName.localeCompare(rightName))
    .map(([name, count]) => `- ${name}: failed in ${count} attempt(s) that passed on a rerun`);
  return ["Tests that failed, then passed on a rerun, in a rerun of the job or in the rerun of its failed tests (flaky, fix them):", ...lines].join("\n");
}
