import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { budgetReport, groupOf, groupsOverBudget, median, unbudgetedGroups } from "../budget/stageBudget.ts";

const job = (name: string, minutes: number) => ({ name, startedAt: "2026-12-13T10:00:00Z", completedAt: new Date(Date.parse("2026-12-13T10:00:00Z") + minutes * 60_000).toISOString() });

describe("stage budget", () => {
  it("reads the group of a check job and keeps other job names as they are", () => {
    assert.equal(groupOf("check (desk)"), "desk");
    assert.equal(groupOf("plan"), "plan");
  });

  it("takes the middle duration, or the mean of the two middle ones", () => {
    assert.equal(median([9, 1, 5]), 5);
    assert.equal(median([4, 1, 3, 10]), 3.5);
  });

  it("names the groups whose median of the week is above their budget, the furthest first", () => {
    const jobs = [job("check (desk)", 30), job("check (desk)", 4), job("check (desk)", 31), job("check (quality)", 10), job("check (static)", 2), job("check (concurrency)", 13)];

    assert.deepEqual(groupsOverBudget(jobs, { desk: 9, quality: 9, static: 4, concurrency: 7 }), [
      { group: "desk", medianMinutes: 30, budgetMinutes: 9, runs: 3 },
      { group: "concurrency", medianMinutes: 13, budgetMinutes: 7, runs: 1 },
      { group: "quality", medianMinutes: 10, budgetMinutes: 9, runs: 1 },
    ]);
  });

  it("is quiet when every group stays within its budget, and names a group that has no budget", () => {
    const jobs = [job("check (static)", 2), job("check (newcomer)", 1), job("checks", 0.1)];

    assert.deepEqual(groupsOverBudget(jobs, { static: 4 }), []);
    assert.deepEqual(unbudgetedGroups(jobs, { static: 4 }, ["static", "newcomer"]), ["newcomer"]);
    assert.deepEqual(unbudgetedGroups([...jobs, job("check (retired)", 3)], { static: 4 }, ["static", "newcomer"]), ["newcomer"]);
    assert.equal(budgetReport([], []), "Every CI group of the week stayed within its budget.");
    assert.equal(
      budgetReport([{ group: "desk", medianMinutes: 30, budgetMinutes: 9, runs: 3 }], ["newcomer"]),
      "CI groups above their budget this week:\n- desk: median 30 min over 3 pull request runs, budget 9 min\n- newcomer: no budget in ci/stage-budget.json",
    );
  });
});
