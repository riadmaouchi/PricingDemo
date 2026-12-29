import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { type DeskMutationReport, filesMatching, mergedDeskMutation, sharedBetweenRunners, wholeDeskMutationParts } from "../src/deskMutationParts.ts";

const reportOf = (testIds: Record<string, string>, files: Record<string, string>): DeskMutationReport => ({
  files: Object.fromEntries(Object.entries(files).map(([path, killer]) => [path, { mutants: [{ id: "0", status: "Killed", coveredBy: Object.values(testIds), killedBy: [killer] }] }])),
  testFiles: { "a.test.ts": { tests: Object.entries(testIds).map(([name, id]) => ({ id, name })) } },
});

describe("whole desk mutation shared between runners", () => {
  it("mutates the files Stryker is configured for, and no other", () => {
    const files = ["apps/client/src/a.ts", "apps/client/src/a.test.ts", "apps/client/src/a.tsx", "packages/desk-kit/src/components/ui/b.ts", "load/c.ts"].map((path) => ({ path, size: 1 }));

    assert.deepEqual(filesMatching(files, ["packages/*/src/**/*.ts", "apps/*/src/**/*.ts", "!**/*.test.ts", "!packages/desk-kit/src/components/ui/**"]).map(({ path }) => path), ["apps/client/src/a.ts"]);
  });

  it("gives every file to one runner, and about the same amount of code to each", () => {
    const files = [90, 50, 40, 30, 20, 10].map((size) => ({ path: `f${size}.ts`, size }));

    assert.deepEqual(sharedBetweenRunners(files, 2), [["f30.ts", "f90.ts"], ["f10.ts", "f20.ts", "f40.ts", "f50.ts"]]);
    assert.deepEqual(sharedBetweenRunners([...files].reverse(), 2), sharedBetweenRunners(files, 2));
  });

  it("keeps of each part the files it mutated, and names each test once although every part numbers them its own way", () => {
    const merged = mergedDeskMutation(
      new Map([
        [1, reportOf({ first: "0", second: "1" }, { "a.ts": "1", "b.ts": "0" })],
        [2, reportOf({ second: "0", first: "1" }, { "a.ts": "0", "b.ts": "0" })],
      ]),
      [["a.ts"], ["b.ts"]],
    );
    const testNames = new Map(merged.testFiles?.["a.test.ts"]?.tests.map(({ id, name }) => [id, name]));
    const mutants = ["a.ts", "b.ts"].map((path) => merged.files[path]?.mutants[0]);

    assert.equal(testNames.size, 2);
    assert.deepEqual(mutants.map((mutant) => mutant?.killedBy?.map((id) => testNames.get(id))), [["second"], ["second"]]);
    assert.notEqual(mutants[0]?.id, mutants[1]?.id);
  });

  it("keeps the earlier results of a part that left no report", () => {
    const merged = mergedDeskMutation(new Map([[2, reportOf({ first: "0" }, { "a.ts": "0", "b.ts": "0" })]]), [["a.ts"], ["b.ts"]]);

    assert.deepEqual(Object.keys(merged.files).sort(), ["a.ts", "b.ts"]);
    assert.throws(() => mergedDeskMutation(new Map(), [["a.ts"]]), /no part/);
  });

  it("runs as many parts in the workflow as the files are shared into, and stops each before its job is cut", () => {
    const workflow = readFileSync(new URL("../../.github/workflows/ci.yml", import.meta.url), "utf8");
    const job = workflow.slice(workflow.indexOf("  desk-mutation-part:"), workflow.indexOf("  desk-mutation-score:"));
    const numberIn = (pattern: RegExp) => Number(pattern.exec(job)?.[1]);

    assert.deepEqual(JSON.parse(/part: (\[.*\])/.exec(job)?.[1] ?? "[]"), Array.from({ length: wholeDeskMutationParts }, (_, index) => index + 1));
    assert.ok(numberIn(/timeout-minutes: (\d+)/) - numberIn(/--longest-minutes=(\d+)/) >= 15);
    assert.match(workflow, /needs: \[plan, build, check, desk-mutation-score\]/);
  });
});
