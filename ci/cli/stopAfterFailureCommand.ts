import { setTimeout as waitFor } from "node:timers/promises";
import { type RunJob, stopDecisionOf } from "../src/stopAfterFailure.ts";

const [failedGroup = ""] = process.argv.slice(2);
const { GITHUB_REPOSITORY: repository, GITHUB_RUN_ID: runId, GITHUB_TOKEN: token } = process.env;
const headers = { Authorization: `Bearer ${token}`, Accept: "application/vnd.github+json", "User-Agent": "pricing-platform-ci" };
const run = `https://api.github.com/repos/${repository}/actions/runs/${runId}`;
const pollInterval = 20_000;
const longestWait = 20 * 60 * 1000;

for (let waited = 0; waited <= longestWait; waited += pollInterval) {
  const answered = await fetch(`${run}/jobs?filter=latest&per_page=100`, { headers });
  if (!answered.ok) {
    console.log(`listing the jobs answered ${answered.status}`);
  } else {
    const { jobs } = (await answered.json()) as { jobs: RunJob[] };
    const decision = stopDecisionOf(jobs, failedGroup);
    if (decision === "nothing-left") {
      console.log("no other group is running");
      process.exit(0);
    }
    if (decision === "cancel") {
      const cancelled = await fetch(`${run}/cancel`, { method: "POST", headers });
      console.log(`${failedGroup} failed and the quick groups are done: the long groups are stopped (cancel answered ${cancelled.status})`);
      process.exit(0);
    }
  }
  await waitFor(pollInterval);
}
console.log("the quick groups are still running after 20 minutes: the run goes on");
