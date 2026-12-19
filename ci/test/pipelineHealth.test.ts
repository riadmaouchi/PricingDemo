import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { failedAttemptJobIds, failedTestsOf, failuresOnMain, flakyTestsReport, healthReport, isGroupRerunningItsTests, type JobAttempt, rerunFlakesOf, unstableJobs } from "../budget/pipelineHealth.ts";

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

  it("keeps the jobs of the failed attempts of unstable jobs, to read their logs", () => {
    const attempts = [
      { ...attempt(1, 1, "check (quality)", "failure"), jobId: 11 },
      { ...attempt(1, 2, "check (quality)", "success"), jobId: 12 },
      { ...attempt(2, 1, "check (desk)", "failure"), jobId: 21 },
    ];

    assert.deepEqual(failedAttemptJobIds(attempts, unstableJobs(attempts)), [11]);
  });

  it("reads the failed tests of a log, whatever the runner", () => {
    const log = [
      "2026-12-17T20:15:20Z 15  : ┆ [1m23s] |  FAIL   browser  src/desk.integration.test.tsx > pricing desk > opens the trader blotter of requests for stream",
      "2026-12-17T20:15:20Z 15  : ┆ [1m23s] |  FAIL  src/desk.integration.test.tsx > pricing desk > opens the trader blotter of requests for stream",
      "\u001b[31mfailed Pricing.Grains.Tests.QuoteStreamGrainTests.A_trade_is_reminded (2s 104ms)\u001b[0m",
      "✖ mutates only changed sources (1.2ms)",
      "  failed: 0",
      "Test Files  1 failed | 69 passed (70)",
    ].join("\n");

    assert.deepEqual(failedTestsOf(log), [
      "mutates only changed sources",
      "Pricing.Grains.Tests.QuoteStreamGrainTests.A_trade_is_reminded",
      "src/desk.integration.test.tsx > pricing desk > opens the trader blotter of requests for stream",
    ]);
  });

  it("ranks the flaky tests by the attempts they failed", () => {
    assert.equal(flakyTestsReport([]), "No test failed and then passed on a rerun this week.");
    assert.equal(
      flakyTestsReport([["b", "a"], ["a"]]),
      "Tests that failed, then passed on a rerun, in a rerun of the job or in the rerun of its failed tests (flaky, fix them):\n- a: failed in 2 attempt(s) that passed on a rerun\n- b: failed in 1 attempt(s) that passed on a rerun",
    );
  });
});

describe("flakes found by the rerun of failed tests", () => {
  it("reads the flaky tests a job reran, once each, and only from the groups that rerun their tests", () => {
    const log = [
      "2026-12-19T13:04:00Z 33  : ┆ flaky test: Pricing.Grains.Tests: Pricing.Grains.Tests.QuoteStreamGrainTests.A_trade_the_journal_could_not_record",
      "2026-12-19T13:04:01Z flaky test: Gateway.Tests: Gateway.Tests.HubTests.Reconnects",
      "2026-12-19T13:04:01Z flaky test: Gateway.Tests: Gateway.Tests.HubTests.Reconnects",
      "2026-12-19T13:05:00Z flaky test: desk: src/quotes/RiskStrip.test.tsx > RiskStrip follows the desk",
      "nothing to see",
    ].join("\n");

    assert.deepEqual(rerunFlakesOf(log), [
      "Gateway.Tests.HubTests.Reconnects",
      "Pricing.Grains.Tests.QuoteStreamGrainTests.A_trade_the_journal_could_not_record",
      "src/quotes/RiskStrip.test.tsx > RiskStrip follows the desk",
    ]);
    assert.equal(isGroupRerunningItsTests("check (quality)"), true);
    assert.equal(isGroupRerunningItsTests("check (desk)"), true);
    assert.equal(isGroupRerunningItsTests("check (images)"), false);
  });
});

