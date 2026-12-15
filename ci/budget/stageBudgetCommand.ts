import { appendFileSync, readFileSync } from "node:fs";
import { allGroups } from "../plan/ciPlan.ts";
import { budgetReport, type FinishedJob, groupsOverBudget, unbudgetedGroups } from "./stageBudget.ts";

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
const budget = JSON.parse(readFileSync(new URL("../stage-budget.json", import.meta.url), "utf8"));
const overBudget = groupsOverBudget(jobs, budget);
const unbudgeted = unbudgetedGroups(jobs, budget, ["plan", ...allGroups]);
const report = budgetReport(overBudget, unbudgeted);
console.log(report);
if (process.env.GITHUB_STEP_SUMMARY) {
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${report}\n`);
}
process.exitCode = overBudget.length + unbudgeted.length === 0 ? 0 : 1;
