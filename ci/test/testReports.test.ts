import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  deskFilesToRerun,
  failedDeskTestsOf,
  flakyLogLines,
  flakyTestsOf,
  groupSummary,
  lastLines,
  outcomeOfTrx,
  rerunFilterOf,
  stabilityReport,
  unstableTestsOf,
} from "../src/testReports.ts";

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

describe("flaky tests", () => {
  const failedFirst = { name: "Pricing.Grains.Tests", total: 40, passed: 38, failed: 2, failedTests: ["Ns.A.Journal_outage", "Ns.B.Delta_band(0.4)"] };

  it("reruns each failed test once by its method, whatever the arguments of a theory", () => {
    assert.deepEqual(rerunFilterOf(["Ns.B.Delta_band(0.4)", "Ns.A.Journal_outage", "Ns.B.Delta_band(0.6)", " "]), ["Ns.A.Journal_outage", "Ns.B.Delta_band"]);
  });

  it("names the tests that failed and then passed on their rerun, and none when the rerun failed or ran nothing", () => {
    assert.deepEqual(flakyTestsOf(failedFirst, { name: "x", total: 3, passed: 3, failed: 0, failedTests: [] }), ["Ns.A.Journal_outage", "Ns.B.Delta_band"]);
    assert.deepEqual(flakyTestsOf(failedFirst, { name: "x", total: 3, passed: 2, failed: 1, failedTests: ["Ns.A.Journal_outage"] }), []);
    assert.deepEqual(flakyTestsOf(failedFirst, { name: "x", total: 0, passed: 0, failed: 0, failedTests: [] }), []);
  });

  it("writes one log line per flaky test and a warning section in the summary of the red group", () => {
    const flaky = [{ name: "Pricing.Grains.Tests", tests: ["Ns.A.Journal_outage"] }];

    assert.deepEqual(flakyLogLines(flaky), ["flaky test: Pricing.Grains.Tests: Ns.A.Journal_outage"]);
    const summary = groupSummary("quality", false, "Pricing.Grains.Tests has flaky tests", [failedFirst], flaky);
    assert.match(summary, /### ❌ quality/);
    assert.match(summary, /Flaky tests \(failed, then passed when rerun alone; the group stays red until they are fixed\):\n- Pricing.Grains.Tests: Ns.A.Journal_outage/);
    assert.doesNotMatch(groupSummary("quality", true, "", [failedFirst]), /Flaky/);
  });
});

describe("stability of the suites", () => {
  it("names the tests whose outcome changed from one repetition to the next, the most unstable first", () => {
    const unstable = unstableTestsOf([
      ["Grains: Ns.Journal", "Grains: Ns.Broken"],
      ["Grains: Ns.Broken", "Gateway: Ns.Hub", "Gateway: Ns.Hub"],
      ["Grains: Ns.Journal", "Grains: Ns.Broken"],
    ]);

    assert.deepEqual(unstable, [
      { test: "Grains: Ns.Journal", failedRepetitions: 2 },
      { test: "Gateway: Ns.Hub", failedRepetitions: 1 },
    ]);
  });

  it("reports the flaky tests and those failing every time, or says the suites held", () => {
    assert.equal(stabilityReport(3, [], []), "3 repetitions of every unit and grain test project.\nNo test changed its outcome from one repetition to the next.");
    const report = stabilityReport(3, [{ test: "Grains: Ns.Journal", failedRepetitions: 2 }], ["Grains: Ns.Broken"]);
    assert.match(report, /Flaky tests \(failed in some repetitions only; fix them\):\n- Grains: Ns.Journal: failed 2 of 3/);
    assert.match(report, /Failing in every repetition:\n- Grains: Ns.Broken/);
  });
});

describe("flaky desk tests", () => {
  const vitestJson = JSON.stringify({
    testResults: [
      {
        name: "/web/src/quotes/RiskStrip.test.tsx",
        assertionResults: [
          { status: "passed", fullName: "RiskStrip shows the limits" },
          { status: "failed", fullName: "RiskStrip follows the desk as it changes" },
        ],
      },
      { name: "/web/src/chains/chainPrecision.test.ts", assertionResults: [{ status: "failed", fullName: "chain precision rounds the forward" }] },
      { name: "/web/src/App.test.tsx", assertionResults: [{ status: "passed", fullName: "App opens" }] },
    ],
  });

  it("reads the failed desk tests with their files, relative to the desk", () => {
    assert.deepEqual(failedDeskTestsOf(vitestJson), [
      { file: "src/quotes/RiskStrip.test.tsx", test: "RiskStrip follows the desk as it changes" },
      { file: "src/chains/chainPrecision.test.ts", test: "chain precision rounds the forward" },
    ]);
    assert.deepEqual(failedDeskTestsOf("not json"), []);
    assert.deepEqual(failedDeskTestsOf("{}"), []);
  });

  it("reruns each failed file once", () => {
    assert.deepEqual(deskFilesToRerun([...failedDeskTestsOf(vitestJson), { file: "src/quotes/RiskStrip.test.tsx", test: "again" }, { file: "", test: "x" }]), [
      "src/chains/chainPrecision.test.ts",
      "src/quotes/RiskStrip.test.tsx",
    ]);
  });
});

