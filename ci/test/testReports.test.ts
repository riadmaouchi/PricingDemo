import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { groupSummary, lastLines, outcomeOfTrx } from "../src/testReports.ts";

const trx = `<?xml version="1.0" encoding="utf-8"?>
<TestRun>
  <Results>
    <UnitTestResult testId="1" testName="Quotes_a_call" outcome="Passed" duration="00:00:00.01" />
    <UnitTestResult testId="2" testName="Refuses_a_put_with_the_terms_of_a_call" outcome="Failed" duration="00:00:00.02" />
  </Results>
  <ResultSummary outcome="Failed">
    <Counters total="2" executed="2" passed="1" failed="1" error="0" />
  </ResultSummary>
</TestRun>`;

describe("test reports", () => {
  it("reads the counters and the failed tests of a TRX report", () => {
    assert.deepEqual(outcomeOfTrx("Quoting.Entities.Tests", trx), {
      name: "Quoting.Entities.Tests",
      total: 2,
      passed: 1,
      failed: 1,
      failedTests: ["Refuses_a_put_with_the_terms_of_a_call"],
    });
  });

  it("reads an empty run from a report without counters", () => {
    assert.deepEqual(outcomeOfTrx("Empty", "<TestRun />"), { name: "Empty", total: 0, passed: 0, failed: 0, failedTests: [] });
  });

  it("summarises a group with its runs, failing ones first, and the tail of the failure", () => {
    const summary = groupSummary("quality", false, "line 1\nline 2\nTests failed", [
      { name: "Gateway.Tests", total: 166, passed: 166, failed: 0, failedTests: [] },
      outcomeOfTrx("Quoting.Entities.Tests", trx),
    ]);

    assert.equal(
      summary,
      [
        "### ❌ quality",
        "",
        "168 tests in 2 runs, 1 failed.",
        "",
        "| Run | Tests | Passed | Failed |",
        "|---|---:|---:|---:|",
        "| Quoting.Entities.Tests | 2 | 1 | 1 |",
        "| Gateway.Tests | 166 | 166 | 0 |",
        "",
        "Failed tests:",
        "- Quoting.Entities.Tests: Refuses_a_put_with_the_terms_of_a_call",
        "",
        "```",
        "line 1\nline 2\nTests failed",
        "```",
        "",
      ].join("\n"),
    );
  });

  it("summarises a passing group without tests in one line", () => {
    assert.equal(groupSummary("deployment", true, "chart rendered", []), "### ✅ deployment\n\n");
  });

  it("keeps the last lines of a long output", () => {
    assert.equal(lastLines("a\nb\nc\nd\n", 2), "c\nd");
  });
});
