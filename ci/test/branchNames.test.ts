import assert from "node:assert/strict";
import { globSync, readFileSync } from "node:fs";
import { describe, it } from "node:test";

const workflows = globSync(["../../.github/workflows/*.yml", "../../.github/actions/*/action.yml"], { cwd: import.meta.dirname });
const chosenByTheAuthorOfAChange = /\bgithub\.head_ref\b|\bpull_request\.head\.(?:ref|label)\b|\bpull_request\.(?:title|body)\b/;
const environmentVariable = /^\s*[A-Z_]+: \$\{\{/;

describe("what the author of a change writes", () => {
  for (const workflow of workflows) {
    it(`reaches the commands of ${workflow.split("/").pop()} through an environment variable only`, () => {
      const pasted = readFileSync(new URL(workflow, import.meta.url), "utf8")
        .split("\n")
        .filter((line) => chosenByTheAuthorOfAChange.test(line) && !environmentVariable.test(line));

      assert.deepEqual(pasted, []);
    });
  }

  it("is looked for in the workflows and in the actions they share", () => {
    assert.ok(workflows.some((workflow) => workflow.endsWith("/ci.yml")));
    assert.ok(workflows.some((workflow) => workflow.endsWith("/action.yml")));
  });
});
