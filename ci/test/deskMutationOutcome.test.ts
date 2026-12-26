import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { deskMutationCommand, deskMutationFailure } from "../src/deskMutationOutcome.ts";

describe("desk mutation", () => {
  it("is interrupted, never killed, so that Stryker keeps what it found", () => {
    assert.deepEqual(deskMutationCommand(160, 3, ["--ignoreStatic"]), [
      "timeout", "-s", "INT", "9600", "node", "node_modules/.bin/stryker", "run", "--concurrency", "3", "--ignoreStatic",
    ]);
  });

  it("says that a stopped run goes on next time", () => {
    assert.match(deskMutationFailure("Saved a partial incremental report to \"reports/stryker-incremental.json\"", 160), /stopped after 160 minutes.*next run goes on/);
  });

  it("tells the score of a finished run that is too low", () => {
    assert.equal(deskMutationFailure("noise\nFinal mutation score 79.1 under breaking threshold 80\n", 160), "Final mutation score 79.1 under breaking threshold 80");
    assert.equal(deskMutationFailure("noise", 160), "desk mutation failed");
  });

  it("stops itself before the job is cut", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");
    const minutesOf = (pattern: RegExp) => {
      const minutes = pattern.exec(workflow);
      assert.ok(minutes, `${pattern} is not in the workflow`);
      return [Number(minutes[1]), Number(minutes[2])];
    };
    const [weeklyJob, nightlyJob] = minutesOf(/matrix\.group == 'desk-mutation' && github\.event\.schedule == '0 3 \* \* 1' && (\d+) \|\| matrix\.group == 'desk-mutation' && (\d+)/);
    const [weeklyRun, nightlyRun] = minutesOf(/--longest-minutes=\$\{\{ github\.event\.schedule == '0 3 \* \* 1' && (\d+) \|\| (\d+) \}\}/);

    assert.ok(weeklyJob - weeklyRun >= 15, "the weekly run leaves too little time to keep its results");
    assert.ok(nightlyJob - nightlyRun >= 15, "the nightly run leaves too little time to keep its results");
  });
});
