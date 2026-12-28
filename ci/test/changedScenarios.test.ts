import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { changedScenariosOf } from "../plan/changedScenarios.ts";

describe("end-to-end scenarios a pull request changes", () => {
  it("names each changed scenario once, in order, whatever else changed", () => {
    const changed = ["web/e2e/tradeJourney.spec.ts", "web/e2e/deskControls.spec.ts", "web/e2e/deskControls.spec.ts", "web/e2e/people.ts", "web/apps/cockpit/src/App.tsx"];

    assert.deepEqual(changedScenariosOf(changed), ["deskControls", "tradeJourney"]);
  });

  it("leaves out the visual references, recorded on another machine, and names no shell could misread", () => {
    assert.deepEqual(changedScenariosOf(["web/e2e/visual.spec.ts", "web/e2e/a;b.spec.ts", "web/e2e/deep/roles.spec.ts"]), []);
  });

  it("travels from the plan to the platform group", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");

    assert.ok(workflow.includes('echo "changed-scenarios=$(jq -r .changedScenarios <<<"$result")"'));
    assert.ok(workflow.includes("changed-scenarios: ${{ steps.plan.outputs.changed-scenarios }}"));
    assert.ok(workflow.includes("format('--changed-scenarios={0}', needs.plan.outputs.changed-scenarios)"));
  });
});
