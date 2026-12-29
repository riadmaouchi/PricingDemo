import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { readFileSync } from "node:fs";
import {
  commitThatFailed,
  durationIssueTitle,
  mainRunsOf,
  openIssueTitled,
  redMainIssueTitle,
  redMainRuns,
  repairs,
  requestsFollowing,
  watchIssueTitle,
  watchReportRequests,
  weeklyRunIssueTitle,
  weeklySchedule,
} from "../src/watchReport.ts";

const runUrl = "https://github.example/runs/7";

const report = "CI groups above their budget this week:\n- static: median 5.1 min over 42 pull request runs, budget 4 min";
const green = { advisoriesPassed: true, durationsPassed: true, durationReport: "" };
const slow = { advisoriesPassed: true, durationsPassed: false, durationReport: report };
const advised = { advisoriesPassed: false, durationsPassed: true, durationReport: "" };
const opened = [
  { number: 5, title: watchIssueTitle },
  { number: 6, title: durationIssueTitle },
];

describe("watch report", () => {
  it("opens the issue of the watch that failed, and only that one", () => {
    const [advisory, ...noOther] = watchReportRequests(advised, [], runUrl);
    const [duration, ...neither] = watchReportRequests(slow, [], runUrl);

    assert.deepEqual([noOther, neither], [[], []]);
    assert.deepEqual([advisory?.method, advisory?.path, advisory?.body.title], ["POST", "issues", watchIssueTitle]);
    assert.ok(advisory?.body.body.startsWith(`The daily watches failed: ${runUrl}`));
    assert.deepEqual([duration?.method, duration?.path, duration?.body.title], ["POST", "issues", durationIssueTitle]);
    assert.ok(duration?.body.body.includes(report));
    assert.doesNotMatch(duration?.body.body ?? "", /advisor|vulnerabilit/i);
  });

  it("comments the open issue instead of opening a second one, and closes the one whose watch passes", () => {
    assert.deepEqual(watchReportRequests(slow, opened, runUrl), [
      { method: "POST", path: "issues/5/comments", body: { body: `Watches are green again: ${runUrl}` } },
      { method: "PATCH", path: "issues/5", body: { state: "closed" } },
      { method: "POST", path: "issues/6/comments", body: { body: `Still above the budget: ${runUrl}\n\n${report}` } },
    ]);
    assert.deepEqual(watchReportRequests(advised, opened, runUrl), [
      { method: "POST", path: "issues/5/comments", body: { body: `Still failing: ${runUrl}` } },
      { method: "POST", path: "issues/6/comments", body: { body: `Every group is back within its budget: ${runUrl}` } },
      { method: "PATCH", path: "issues/6", body: { state: "closed" } },
    ]);
  });

  it("does nothing when the watches pass and no issue is open, whatever a pull request is called", () => {
    assert.deepEqual(watchReportRequests(green, [{ number: 3, title: "Something else" }, { number: 4, title: watchIssueTitle, pull_request: {} }], runUrl), []);
  });

  it("says that the durations were not measured rather than nothing", () => {
    assert.match(watchReportRequests({ ...slow, durationReport: "" }, [], runUrl)[0]?.body.body ?? "", /could not be measured/);
  });

  it("is told by the workflow which watch failed", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/watches.yml", import.meta.url), "utf8");

    assert.match(workflow, /--advisories-passed=\$\{\{ steps\.watch\.outcome == 'success' \}\}/);
    assert.match(workflow, /--durations-passed=\$\{\{ steps\.budget\.outcome == 'success' \}\}/);
    assert.match(workflow, /DURATION_REPORT: \$\{\{ steps\.budget\.outputs\.report \}\}/);
  });
});

describe("red main", () => {
  const run = "https://github.com/o/r/actions/runs/1";

  it("opens one issue when main turns red, comments while it stays red, and closes it once green", () => {
    const [opened] = requestsFollowing(redMainRuns(run, "abc123"), false, undefined);
    assert.equal(opened?.path, "issues");
    assert.equal(opened?.body.title, redMainIssueTitle);
    assert.match(opened?.body.body ?? "", /failed at abc123/);
    assert.deepEqual(requestsFollowing(redMainRuns(run, "def456"), false, 7), [{ method: "POST", path: "issues/7/comments", body: { body: `Still red at def456: ${run}` } }]);
    assert.deepEqual(requestsFollowing(redMainRuns(run, "0a1b2c"), true, 7), [
      { method: "POST", path: "issues/7/comments", body: { body: `main is green again at 0a1b2c: ${run}` } },
      { method: "PATCH", path: "issues/7", body: { state: "closed" } },
    ]);
    assert.deepEqual(requestsFollowing(redMainRuns(run, "0a1b2c"), true, undefined), []);
  });

  it("is repaired by the commit that failed or a later one, never by an older one that finished after it", () => {
    const failed = "fede142684d8eaf4fbda4bb4a5d4f62e58cc698b";
    const [opened] = requestsFollowing(redMainRuns(run, failed), false, undefined);
    assert.equal(commitThatFailed(opened?.body.body), failed);
    assert.equal(commitThatFailed(null), undefined);
    assert.deepEqual(["ahead", "identical", "behind", "diverged"].map(repairs), [true, true, false, false]);
  });

  it("finds the open issue by its title, never a pull request", () => {
    assert.equal(openIssueTitled([{ number: 3, title: redMainIssueTitle, pull_request: {} }, { number: 4, title: redMainIssueTitle }], redMainIssueTitle), 4);
    assert.equal(openIssueTitled([{ number: 5, title: "other" }], redMainIssueTitle), undefined);
  });
});

describe("weekly run", () => {
  const run = "https://github.com/o/r/actions/runs/2";

  it("keeps an issue of its own, which a green push or a green night never closes", () => {
    const weekly = mainRunsOf(weeklySchedule, run, "abc123");
    const [opened] = requestsFollowing(weekly, false, undefined);

    assert.equal(opened?.body.title, weeklyRunIssueTitle);
    assert.match(opened?.body.body ?? "", /weekly run of main failed at abc123: https:.*\n\n.*a year ahead/);
    for (const other of ["", "0 2 * * 0,2-6"]) {
      assert.equal(mainRunsOf(other, run, "abc123").title, redMainIssueTitle);
    }
    assert.deepEqual(
      requestsFollowing(weekly, true, 9).map((request) => [request.method, request.path]),
      [
        ["POST", "issues/9/comments"],
        ["PATCH", "issues/9"],
      ],
    );
  });

  it("is recognised by the schedule the workflow really runs it on", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");

    assert.ok(workflow.includes(`- cron: "${weeklySchedule}"`));
    assert.match(workflow, /SCHEDULE: \$\{\{ github\.event\.schedule \}\}\n\s+run: node ci\/cli\/redMainCommand\.ts/);
  });
});
