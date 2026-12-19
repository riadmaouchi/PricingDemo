import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { allocationsOf, overspent, recordedBudget } from "../benchmarkBudget.ts";

describe("benchmark allocation budget", () => {
  it("reads the allocations of every benchmark and ignores those without memory diagnosis", () => {
    const allocations = allocationsOf([
      { Benchmarks: [{ FullName: "CompositeSpot.Record", Memory: { BytesAllocatedPerOperation: 0 } }, { FullName: "Revalue(StrikeCount: 500)", Memory: { BytesAllocatedPerOperation: 168283 } }, { FullName: "WithoutMemoryDiagnoser" }] },
      {},
    ]);

    assert.deepEqual([...allocations], [["CompositeSpot.Record", 0], ["Revalue(StrikeCount: 500)", 168283]]);
  });

  it("lets a benchmark allocate ten percent more plus a little slack", () => {
    const budget = { Revalue: 1000, Record: 0 };

    assert.deepEqual(overspent(budget, new Map([["Revalue", 1164], ["Record", 64]])), []);
    assert.deepEqual(overspent(budget, new Map([["Revalue", 1165], ["Record", 0]])), ["Revalue: allocates 1165 B/op, budget 1000 B/op (ceiling 1164)"]);
    assert.deepEqual(overspent(budget, new Map([["Revalue", 1000], ["Record", 65]])), ["Record: allocates 65 B/op, budget 0 B/op (ceiling 64)"]);
  });

  it("reports new and vanished benchmarks so the budget stays complete", () => {
    assert.deepEqual(overspent({ Gone: 10 }, new Map([["New", 20]])), ["New: no allocation budget yet (20 B/op); record it with --record", "Gone: budgeted but not measured; remove it from the budget or run it"]);
  });

  it("records the measured allocations rounded and sorted by name", () => {
    assert.deepEqual(Object.entries(recordedBudget(new Map([["b", 2.6], ["a", 1.2]]))), [["a", 1], ["b", 3]]);
  });

  it("fails the command over budget, records a budget, and refuses a run without report", () => {
    const workspace = mkdtempSync(join(tmpdir(), "benchmarks-"));
    mkdirSync(join(workspace, "BenchmarkDotNet.Artifacts", "results", "nested"), { recursive: true });
    mkdirSync(join(workspace, "benchmarks"));
    writeFileSync(join(workspace, "BenchmarkDotNet.Artifacts", "results", "nested", "Pricing.Benchmarks.X-report-full-compressed.json"), JSON.stringify({ Benchmarks: [{ FullName: "X", Memory: { BytesAllocatedPerOperation: 500 } }] }));
    const budget = join(workspace, "benchmarks", "allocation-budget.json");
    writeFileSync(budget, JSON.stringify({ X: 100 }));
    const command = new URL("../benchmarkBudgetCommand.ts", import.meta.url).pathname;

    assert.equal(spawnSync(process.execPath, [command], { cwd: workspace }).status, 1);
    execFileSync(process.execPath, [command, "--record"], { cwd: workspace });
    assert.deepEqual(JSON.parse(readFileSync(budget, "utf8")), { X: 500 });
    assert.equal(spawnSync(process.execPath, [command], { cwd: workspace }).status, 0);
    assert.equal(spawnSync(process.execPath, [command], { cwd: mkdtempSync(join(tmpdir(), "empty-")) }).status, 1);
  });

  it("leaves the budgets of benchmarks a pull request did not run alone when only the selected ones ran", () => {
    const measured = new Map([["Selected.Benchmark", 100]]);
    const budget = { "Selected.Benchmark": 100, "Other.Benchmark": 50 };

    assert.deepEqual(overspent(budget, measured, false), []);
    assert.deepEqual(overspent(budget, measured), ["Other.Benchmark: budgeted but not measured; remove it from the budget or run it"]);
  });
});
