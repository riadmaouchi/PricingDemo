import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { stopDecisionOf } from "../src/stopAfterFailure.ts";

const job = (name: string, status: string, conclusion: string | null = null) => ({ name, status, conclusion });

describe("stop the long groups of a pull request once a group failed", () => {
  it("waits for the quick groups so their errors are seen in the same round", () => {
    assert.equal(stopDecisionOf([job("check (desk)", "in_progress"), job("check (static)", "in_progress"), job("check (mutation)", "in_progress")], "check (desk)"), "wait");
    assert.equal(stopDecisionOf([job("check (desk)", "in_progress"), job("check (contracts)", "queued"), job("check (quality)", "in_progress")], "check (desk)"), "wait");
    assert.equal(stopDecisionOf([job("check (static)", "in_progress"), job("check (deployment)", "in_progress"), job("check (quality)", "in_progress")], "check (static)"), "wait");
  });

  it("stops the run once only long groups remain, the failed group itself excluded", () => {
    assert.equal(stopDecisionOf([job("check (static)", "in_progress"), job("check (deployment)", "completed", "success"), job("check (mutation)", "in_progress")], "check (static)"), "cancel");
    assert.equal(stopDecisionOf([job("check (desk)", "in_progress"), job("check (quality)", "queued"), job("checks", "queued")], "check (desk)"), "cancel");
  });

  it("has nothing to stop when no other group runs, whatever the aggregate jobs do", () => {
    assert.equal(stopDecisionOf([job("check (desk)", "in_progress"), job("check (static)", "completed", "success"), job("checks", "queued"), job("release", "queued")], "check (desk)"), "nothing-left");
    assert.equal(stopDecisionOf([], "check (desk)"), "nothing-left");
  });
});
