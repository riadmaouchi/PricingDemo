import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { readFileSync } from "node:fs";
import {
  mainRunsOf,
  openIssueTitled,
  openWatchIssueOf,
  redMainIssueTitle,
  redMainRuns,
  requestsFollowing,
  watchIssueTitle,
  watchReportRequests,
  weeklyRunIssueTitle,
  weeklySchedule,
} from "../src/watchReport.ts";

const runUrl = "https://github.example/runs/7";

describe("watch report", () => {
  it("opens one issue when the watches fail and none is open", () => {
    const requests = watchReportRequests(false, undefined, runUrl);

    assert.equal(requests.length, 1);
    assert.deepEqual([requests[0].method, requests[0].path, requests[0].body.title], ["POST", "issues", watchIssueTitle]);
    assert.ok(requests[0].body.body.startsWith(`The daily watches failed: ${runUrl}`));
  });

  it("comments the open issue instead of opening a second one while the watches keep failing", () => {
    assert.deepEqual(watchReportRequests(false, 12, runUrl), [
      { method: "POST", path: "issues/12/comments", body: { body: `Still failing: ${runUrl}` } },
    ]);
  });

  it("says the watches are green again, then closes the issue", () => {
    assert.deepEqual(watchReportRequests(true, 12, runUrl), [
      { method: "POST", path: "issues/12/comments", body: { body: `Watches are green again: ${runUrl}` } },
      { method: "PATCH", path: "issues/12", body: { state: "closed" } },
    ]);
  });

  it("does nothing when the watches pass and no issue is open", () => {
    assert.deepEqual(watchReportRequests(true, undefined, runUrl), []);
  });

  it("finds the watch issue by its title, never a pull request nor another issue", () => {
    assert.equal(
      openWatchIssueOf([
        { number: 3, title: "Something else" },
        { number: 4, title: watchIssueTitle, pull_request: {} },
        { number: 5, title: watchIssueTitle },
      ]),
      5,
    );
    assert.equal(openWatchIssueOf([{ number: 3, title: "Something else" }]), undefined);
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
