import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { changedLinesOf, withChangedLines } from "../plan/changedLines.ts";

const diff = [
  "diff --git a/src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs b/src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs",
  "--- a/src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs",
  "+++ b/src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs",
  "@@ -28,0 +29 @@ public sealed partial class QuoteBlotterGrain",
  "+        followed.FollowDeskHalt(desk.IsHalted);",
  "@@ -176,3 +177,8 @@ public sealed partial class QuoteBlotterGrain",
  "@@ -200,4 +210,0 @@ removed lines only",
  "diff --git a/src/Quoting/Quoting.Grains/QuoteStreamActions.cs b/src/Quoting/Quoting.Grains/QuoteStreamActions.cs",
  "--- /dev/null",
  "+++ b/src/Quoting/Quoting.Grains/QuoteStreamActions.cs",
  "@@ -0,0 +1,25 @@",
  "diff --git a/src/Old.cs b/src/Old.cs",
  "--- a/src/Old.cs",
  "+++ /dev/null",
  "@@ -1,3 +0,0 @@",
].join("\n");

describe("changed lines of a pull request", () => {
  it("reads the lines each hunk adds or changes in the new file, and nothing of a removal", () => {
    assert.deepEqual(
      [...changedLinesOf(diff)],
      [
        ["src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs", [{ first: 29, last: 29 }, { first: 177, last: 184 }]],
        ["src/Quoting/Quoting.Grains/QuoteStreamActions.cs", [{ first: 1, last: 25 }]],
      ],
    );
  });

  it("names the changed lines of each mutated source, and leaves tests, unknown files and full runs whole", () => {
    const lines = changedLinesOf(diff);

    assert.equal(
      withChangedLines(
        "src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs,src/Quoting/Quoting.Grains/Other.cs,tests/Pricing.Grains.Tests/FollowedRequestsTests.cs",
        lines,
      ),
      "src/Quoting/Quoting.Grains/QuoteBlotterGrain.cs#29-29+177-184,src/Quoting/Quoting.Grains/Other.cs,tests/Pricing.Grains.Tests/FollowedRequestsTests.cs",
    );
    assert.equal(withChangedLines("*", lines), "*");
    assert.equal(withChangedLines("", lines), "");
  });
});
