import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { openWatchIssueOf, watchIssueTitle, watchReportRequests } from "../src/watchReport.ts";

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
