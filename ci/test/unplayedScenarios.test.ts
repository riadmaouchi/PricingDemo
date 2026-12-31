import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { smokeTests, scenariosAfterTheSmokeTests } from "../src/platformInstall.ts";
import { everyScenarioIsPlayed, listOfUnplayedScenarios, scenarioTags } from "../src/unplayedScenarios.ts";

describe("end-to-end scenarios no run plays", () => {
  it("are refused by name", () => {
    const listed = "Listing tests:\n  [chromium] › roles.spec.ts:5:1 › a client sees no blotter\nTotal: 1 test in 1 file\n";

    assert.throws(() => everyScenarioIsPlayed(listed), /@workstation:\n {2}\[chromium\] › roles\.spec\.ts:5:1 › a client sees no blotter/);
  });

  it("are none when the list is empty", () => {
    assert.equal(everyScenarioIsPlayed("Listing tests:\nTotal: 0 tests in 0 files\n"), "every end-to-end scenario says when it runs");
  });

  it("are never taken for none when Playwright listed nothing at all", () => {
    assert.throws(() => everyScenarioIsPlayed("Error: Cannot find module"), /could not be listed/);
  });

  it("are looked for outside the tags that the runs of the platform play", () => {
    const played = `${smokeTests(1)} ${scenariosAfterTheSmokeTests("", "")}`.match(/--grep (@\w+)/g)?.map((option) => option.slice("--grep ".length)) ?? [];

    assert.deepEqual(played, ["@smoke", "@nightly", "@outage"]);
    assert.deepEqual(played.filter((tag) => !scenarioTags.includes(tag)), []);
    assert.equal(listOfUnplayedScenarios.at(-1), "@smoke|@nightly|@outage|@calibration|@workstation");
  });
});
