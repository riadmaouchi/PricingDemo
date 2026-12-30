import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { pausesBeforeStartingAgainInSeconds, startedAgainWhenItFails } from "../src/startedAgain.ts";

function runsUntilItPasses(failuresFirst: number): { status: number | null; runs: number } {
  const directory = mkdtempSync(join(tmpdir(), "started-again-"));
  const runs = join(directory, "runs");
  try {
    const command = `{ echo run >> "${runs}"; [ "$(wc -l < "${runs}")" -gt ${failuresFirst} ]; }`;
    const { status } = spawnSync("sh", ["-c", startedAgainWhenItFails(command, [0, 0])]);
    return { status, runs: readFileSync(runs, "utf8").trim().split("\n").length };
  } finally {
    rmSync(directory, { recursive: true });
  }
}

describe("a step started again when it fails", () => {
  it("runs once when it passes", () => {
    assert.deepEqual(runsUntilItPasses(0), { status: 0, runs: 1 });
  });

  it("passes as soon as one run passes, the last one included", () => {
    assert.deepEqual(runsUntilItPasses(1), { status: 0, runs: 2 });
    assert.deepEqual(runsUntilItPasses(2), { status: 0, runs: 3 });
  });

  it("fails once every run failed", () => {
    assert.deepEqual(runsUntilItPasses(9), { status: 1, runs: 3 });
  });

  it("waits longer each time", () => {
    assert.deepEqual([...pausesBeforeStartingAgainInSeconds].sort((left, right) => left - right), pausesBeforeStartingAgainInSeconds);
  });
});
