import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { failuresOnMain, healthReport, type JobAttempt, unstableJobs } from "../budget/pipelineHealth.ts";

const attempt = (runId: number, attemptNumber: number, name: string, conclusion: string, onMain = false): JobAttempt => ({ runId, attempt: attemptNumber, name, conclusion, onMain });

describe("pipeline health", () => {
  it("names a job that failed and passed only on a rerun of the same run", () => {
    const attempts = [
      attempt(1, 1, "check (quality)", "failure"),
      attempt(1, 2, "check (quality)", "failure"),
      attempt(1, 3, "check (quality)", "success"),
      attempt(1, 1, "check (desk)", "success"),
      attempt(2, 1, "check (contracts)", "failure"),
      attempt(3, 2, "check (static)", "success"),
      attempt(4, 1, "check (images)", "failure"),
      attempt(4, 2, "check (images)", "cancelled"),
    ];

    assert.deepEqual(unstableJobs(attempts), [{ group: "quality", runId: 1, failedAttempts: 2 }]);
  });

  it("counts the groups whose latest attempt on main failed", () => {
    const attempts = [
      attempt(10, 1, "check (quality)", "failure", true),
      attempt(10, 2, "check (quality)", "success", true),
      attempt(11, 1, "check (benchmarks)", "failure", true),
      attempt(12, 1, "check (benchmarks)", "failure", true),
      attempt(12, 1, "check (contracts)", "failure", true),
      attempt(13, 1, "check (desk)", "failure", false),
    ];

    assert.deepEqual([...failuresOnMain(attempts)], [
      ["benchmarks", 2],
      ["contracts", 1],
    ]);
  });

  it("writes one report with links to the runs to read", () => {
    const runUrl = (runId: number) => `https://ci.example/runs/${runId}`;

    assert.equal(healthReport([], new Map(), runUrl), "No CI job of the week passed only on a rerun.\n\nNo run of main ended red this week.");
    assert.equal(
      healthReport([{ group: "quality", runId: 7, failedAttempts: 1 }], new Map([["benchmarks", 2]]), runUrl),
      "CI jobs of the week that passed only on a rerun (unstable, find the cause):\n- quality: failed 1 time(s), then passed on a rerun of https://ci.example/runs/7\n\nGroups that ended red on main this week:\n- benchmarks: 2 run(s) of main ended red",
    );
  });
});
