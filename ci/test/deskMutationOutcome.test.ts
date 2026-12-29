import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { deskMutationCommand, deskMutationFailure, measuredEveryMutant } from "../src/deskMutationOutcome.ts";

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

  it("passes for a part of the desk once every mutant is measured, whatever the score of that part", () => {
    assert.ok(measuredEveryMutant("Final mutation score 79.1 under breaking threshold 80"));
    assert.ok(!measuredEveryMutant("Saved a partial incremental report"));
  });

  it("stops itself before the job is cut", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");
    const minutesOf = (pattern: RegExp) => Number(pattern.exec(workflow)?.[1]);

    assert.ok(minutesOf(/matrix\.group == 'desk-mutation' && (\d+)/) - minutesOf(/--longest-minutes=(\d+)/) >= 15);
  });
});
