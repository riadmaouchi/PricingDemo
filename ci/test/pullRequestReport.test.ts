import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { commentBodyOf, markerOf, reportActionOf } from "../src/pullRequestReport.ts";

const failed = { group: "quality", passed: false, summary: "### ❌ quality\n\nexit code: 1\n", runUrl: "https://ci/run/1" };
const passed = { ...failed, passed: true, runUrl: "https://ci/run/2" };

describe("pull request report", () => {
  it("writes the failing group, its summary and a link to its reports", () => {
    const body = commentBodyOf(failed);

    assert.ok(body.startsWith(markerOf("quality")));
    assert.match(body, /❌ \*\*check \(quality\)\*\* failed\. \[Run and reports\]\(https:\/\/ci\/run\/1\)/);
    assert.match(body, /exit code: 1/);
  });

  it("keeps a very long summary within one comment", () => {
    const body = commentBodyOf({ ...failed, summary: "x".repeat(70_000) });

    assert.ok(body.length < 61_000);
    assert.match(body, /…/);
  });

  it("opens one comment per failing group, updates it, says when it passes again and stays silent otherwise", () => {
    assert.deepEqual(reportActionOf(failed, []), { kind: "create", body: commentBodyOf(failed) });
    assert.deepEqual(reportActionOf(passed, []), { kind: "none" });

    const ofQuality = { id: 7, body: commentBodyOf(failed) };
    const ofDesk = { id: 8, body: commentBodyOf({ ...failed, group: "desk" }) };
    assert.deepEqual(reportActionOf(passed, [ofDesk, ofQuality]), { kind: "update", id: 7, body: commentBodyOf(passed) });
    assert.deepEqual(reportActionOf(failed, [ofQuality]), { kind: "none" });
    assert.deepEqual(reportActionOf({ ...failed, runUrl: "https://ci/run/3" }, [ofQuality]).kind, "update");
  });
});
