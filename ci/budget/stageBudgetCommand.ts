import { appendFileSync, readFileSync } from "node:fs";
import { allGroups } from "../plan/ciPlan.ts";
import { failedAttemptJobIds, failedTestsOf, failuresOnMain, flakyTestsReport, healthReport, isGroupRerunningItsTests, type JobAttempt, rerunFlakesOf, unstableJobs } from "./pipelineHealth.ts";
import { budgetReport, type FinishedJob, groupsOverBudget, runnerMinutesByGroup, runnerMinutesReport, unbudgetedGroups } from "./stageBudget.ts";

const repository = process.env.GITHUB_REPOSITORY;
const token = process.env.GITHUB_TOKEN;
const since = new Date(Date.now() - 7 * 24 * 3_600_000).toISOString().slice(0, 10);
const github = async (path: string) => {
  const response = await fetch(`https://api.github.com/repos/${repository}/${path}`, { headers: { authorization: `Bearer ${token}`, accept: "application/vnd.github+json" } });
  if (!response.ok) {
    throw new Error(`GitHub answered ${response.status} for ${path}`);
  }
  return response.json();
};

const runs = (await github(`actions/workflows/ci.yml/runs?event=pull_request&status=success&created=>=${since}&per_page=100`)).workflow_runs as { id: number }[];
const jobs: FinishedJob[] = [];
for (const run of runs) {
  const answer = await github(`actions/runs/${run.id}/jobs?per_page=100`);
  for (const job of answer.jobs as { name: string; conclusion: string; started_at: string; completed_at: string }[]) {
    if (job.conclusion === "success") {
      jobs.push({ name: job.name, startedAt: job.started_at, completedAt: job.completed_at });
    }
  }
}
type JobAnswer = { id: number; name: string; conclusion: string };
const weekRuns = (await github(`actions/workflows/ci.yml/runs?created=>=${since}&per_page=100`)).workflow_runs as { id: number; run_attempt: number; head_branch: string; event: string }[];
const attempts: JobAttempt[] = [];
for (const run of weekRuns) {
  const onMain = run.head_branch === "main" && run.event === "push";
  if (!onMain && run.run_attempt === 1) {
    continue;
  }
  for (let attempt = 1; attempt <= run.run_attempt; attempt++) {
    const answer = await github(`actions/runs/${run.id}/attempts/${attempt}/jobs?per_page=100`);
    for (const job of answer.jobs as JobAnswer[]) {
      attempts.push({ runId: run.id, attempt, name: job.name, conclusion: job.conclusion, onMain, jobId: job.id });
    }
  }
}
const everyJobOfTheWeek: FinishedJob[] = [];
const jobsRerunningTests: number[] = [];
for (const run of weekRuns) {
  const answer = await github(`actions/runs/${run.id}/jobs?per_page=100`);
  for (const job of answer.jobs as { id: number; name: string; conclusion: string | null; started_at: string | null; completed_at: string | null }[]) {
    if (job.started_at !== null && job.completed_at !== null) {
      everyJobOfTheWeek.push({ name: job.name, startedAt: job.started_at, completedAt: job.completed_at });
    }
    if ((job.conclusion === "success" || job.conclusion === "failure") && isGroupRerunningItsTests(job.name)) {
      jobsRerunningTests.push(job.id);
    }
  }
}
const unstable = unstableJobs(attempts);
const failedTestsPerAttempt: string[][] = [];
for (const jobId of failedAttemptJobIds(attempts, unstable)) {
  const response = await fetch(`https://api.github.com/repos/${repository}/actions/jobs/${jobId}/logs`, { headers: { authorization: `Bearer ${token}` } });
  failedTestsPerAttempt.push(response.ok ? failedTestsOf(await response.text()) : []);
}
for (const jobId of jobsRerunningTests) {
  const response = await fetch(`https://api.github.com/repos/${repository}/actions/jobs/${jobId}/logs`, { headers: { authorization: `Bearer ${token}` } });
  const flakes = response.ok ? rerunFlakesOf(await response.text()) : [];
  if (flakes.length > 0) {
    failedTestsPerAttempt.push(flakes);
  }
}
const runUrlOf = (runId: number) => `https://github.com/${repository}/actions/runs/${runId}`;
const health = [healthReport(unstable, failuresOnMain(attempts), runUrlOf), flakyTestsReport(failedTestsPerAttempt)].join("\n\n");
const budget = JSON.parse(readFileSync(new URL("../stage-budget.json", import.meta.url), "utf8"));
const overBudget = groupsOverBudget(jobs, budget);
const unbudgeted = unbudgetedGroups(jobs, budget, ["plan", ...allGroups]);
const durations = budgetReport(overBudget, unbudgeted);
const report = `${durations}\n\n${runnerMinutesReport(runnerMinutesByGroup(everyJobOfTheWeek))}\n\n${health}`;
console.log(report);
if (process.env.GITHUB_STEP_SUMMARY) {
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${report}\n`);
}
if (process.env.GITHUB_OUTPUT) {
  appendFileSync(process.env.GITHUB_OUTPUT, `report<<END_OF_DURATIONS\n${durations}\nEND_OF_DURATIONS\n`);
}
process.exitCode = overBudget.length + unbudgeted.length === 0 ? 0 : 1;
