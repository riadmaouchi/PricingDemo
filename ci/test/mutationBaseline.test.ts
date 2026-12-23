import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { baselineCommitOf, baselineFollowingRenames, deskRenamesOf } from "../src/mutationBaseline.ts";

describe("desk mutation baseline", () => {
  it("reads the desk files git found renamed, relative to the desk, and nothing else", () => {
    const renames = deskRenamesOf(
      [
        "R100\tweb/src/chains/traderBoard.ts\tweb/packages/desk-kit/src/chains/traderBoard.ts",
        "R087\tweb/src/App.tsx\tweb/apps/cockpit/src/App.tsx",
        "M\tweb/package.json",
        "R100\tdocs/old.md\tdocs/new.md",
        "A\tweb/apps/cockpit/package.json",
        "",
      ].join("\n"),
    );

    assert.deepEqual(
      [...renames],
      [
        ["src/chains/traderBoard.ts", "packages/desk-kit/src/chains/traderBoard.ts"],
        ["src/App.tsx", "apps/cockpit/src/App.tsx"],
      ],
    );
  });

  it("moves the results of a renamed file to its new path, sources and tests alike, and keeps the rest", () => {
    const report = {
      schemaVersion: "2",
      files: { "src/App.tsx": { source: "app" }, "src/kept.ts": { source: "kept" } },
      testFiles: { "src/App.test.tsx": { tests: [] } },
    };
    const renames = new Map([
      ["src/App.tsx", "apps/cockpit/src/App.tsx"],
      ["src/App.test.tsx", "apps/cockpit/src/App.test.tsx"],
    ]);

    assert.deepEqual(baselineFollowingRenames(report, renames), {
      schemaVersion: "2",
      files: { "apps/cockpit/src/App.tsx": { source: "app" }, "src/kept.ts": { source: "kept" } },
      testFiles: { "apps/cockpit/src/App.test.tsx": { tests: [] } },
    });
    assert.equal(baselineFollowingRenames(report, new Map()), report);
    assert.deepEqual(baselineFollowingRenames({ schemaVersion: "2" }, renames), { schemaVersion: "2", files: undefined, testFiles: undefined });
  });

  it("reads the commit a baseline was saved at from the cache key it was restored with", () => {
    assert.equal(baselineCommitOf("desk-mutation-main-0123456789abcdef0123456789abcdef01234567"), "0123456789abcdef0123456789abcdef01234567");
    assert.equal(baselineCommitOf(" desk-mutation-feat/x-0123456789abcdef0123456789abcdef01234567\n"), "0123456789abcdef0123456789abcdef01234567");
    assert.equal(baselineCommitOf(""), null);
    assert.equal(baselineCommitOf("desk-mutation-main-"), null);
  });
});
