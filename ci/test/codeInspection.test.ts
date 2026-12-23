import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { findingsByFile, improvements, inspectedFilesOf, regressions, verdictOf } from "../src/codeInspection.ts";

const at = (ruleId: string, uri: string, level?: string) => ({ ruleId, level, locations: [{ physicalLocation: { artifactLocation: { uri } } }] });

describe("code inspection", () => {
  it("counts warnings and errors per file and rule, never suggestions", () => {
    const report = {
      runs: [
        {
          results: [
            at("UnusedVariable", "src/B.cs", "warning"),
            at("UnusedVariable", "src/B.cs", "warning"),
            at("ArrangeTypeModifiers", "src/A.cs", "error"),
            at("MemberCanBePrivate.Global", "src/A.cs", "note"),
          ],
        },
      ],
    };

    assert.deepEqual(findingsByFile(report), { "src/A.cs": { ArrangeTypeModifiers: 1 }, "src/B.cs": { UnusedVariable: 2 } });
  });

  it("reports a file whose rule is found more often than its baseline, a new file included", () => {
    assert.deepEqual(regressions({ "src/A.cs": { UnusedVariable: 1 } }, { "src/A.cs": { UnusedVariable: 2 }, "src/C.cs": { RedundantCast: 1 } }), [
      "src/A.cs: UnusedVariable 2 finding(s), baseline 1",
      "src/C.cs: RedundantCast 1 finding(s), baseline 0",
    ]);
    assert.deepEqual(regressions({ "src/A.cs": { UnusedVariable: 2 } }, { "src/A.cs": { UnusedVariable: 2 } }), []);
  });

  it("asks to lower the baseline only for files that were inspected", () => {
    const baseline = { "src/A.cs": { UnusedVariable: 2 }, "src/B.cs": { RedundantCast: 1 } };

    assert.deepEqual(improvements(baseline, { "src/A.cs": { UnusedVariable: 1 } }, ["src/A.cs"]), [
      "src/A.cs: UnusedVariable 1 finding(s), baseline 2; record the lower baseline",
    ]);
    assert.equal(improvements(baseline, {}).length, 2);
  });

  it("passes a change whose files keep their findings and fails one that adds a finding", () => {
    const baseline = { "src/A.cs": { UnusedVariable: 1 } };

    assert.equal(verdictOf(baseline, { "src/A.cs": { UnusedVariable: 1 } }, ["src/A.cs"]).passed, true);
    assert.equal(verdictOf(baseline, { "src/A.cs": { UnusedVariable: 1, RedundantCast: 1 } }, ["src/A.cs"]).passed, false);
  });
});

describe("files inspected by a pull request", () => {
  it("inspects only the changed C# files, and the whole solution for every other change", () => {
    assert.deepEqual(inspectedFilesOf("src/B.cs, tests/A.cs,src/B.cs,web/x.ts"), ["src/B.cs", "tests/A.cs"]);
    assert.equal(inspectedFilesOf("*"), undefined);
    assert.deepEqual(inspectedFilesOf("src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs#29-29+177-184,tests/A.cs"), ["src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs", "tests/A.cs"]);
    assert.equal(inspectedFilesOf(""), undefined);
    assert.equal(inspectedFilesOf("docs/a.md"), undefined);
  });
});
