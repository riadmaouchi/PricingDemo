import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { changedLinesOf, deskFilesWithChangedLines, testsOnlyAddedToOf, withChangedLines } from "../plan/changedLines.ts";
import { mutationScopeOf } from "../src/mutationScope.ts";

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

const fileDiff = (before: string, after: string, ...hunks: string[]) =>
  [`diff --git a/x b/x`, `--- ${before}`, `+++ ${after}`, ...hunks].join("\n");
const changedTest = (name: string, ...hunks: string[]) => fileDiff(`a/tests/Pricing.Grains.Tests/${name}`, `b/tests/Pricing.Grains.Tests/${name}`, ...hunks);
const addition = "@@ -12,0 +13,2 @@ public sealed class A\n+    [Fact]\n+    public void B()";
const change = "@@ -40 +42 @@ public sealed class A\n-        old\n+        new";

describe("tests a pull request only adds to", () => {
  it("are those whose every hunk removes nothing", () => {
    const source = fileDiff("a/src/A.cs", "b/src/A.cs", addition);
    const all = [
      changedTest("AddedToTests.cs", addition, addition),
      changedTest("ChangedTests.cs", addition, change),
      changedTest("ShortenedTests.cs", "@@ -5,2 +4,0 @@\n--- a removed comment\n-        gone"),
      source,
    ].join("\n");

    assert.deepEqual([...testsOnlyAddedToOf(all)], ["tests/Pricing.Grains.Tests/AddedToTests.cs"]);
    assert.deepEqual([...testsOnlyAddedToOf("")], []);
  });

  it("count a new test file, unless another one disappears: it may be the same one renamed with fewer tests", () => {
    const created = fileDiff("/dev/null", "b/tests/Pricing.Grains.Tests/NewTests.cs", "@@ -0,0 +1,9 @@");
    const removed = fileDiff("a/tests/Pricing.Grains.Tests/OldTests.cs", "/dev/null", "@@ -1,20 +0,0 @@");
    const removedSource = fileDiff("a/src/Old.cs", "/dev/null", "@@ -1,20 +0,0 @@");
    const addedTo = changedTest("AddedToTests.cs", addition);

    assert.deepEqual([...testsOnlyAddedToOf([created, removedSource].join("\n"))], ["tests/Pricing.Grains.Tests/NewTests.cs"]);
    assert.deepEqual([...testsOnlyAddedToOf([created, removed, addedTo].join("\n"))], ["tests/Pricing.Grains.Tests/AddedToTests.cs"]);
  });

  it("no longer have their whole subject mutated, only the source lines the pull request changed", () => {
    const grains = { testProject: "tests/Pricing.Grains.Tests", project: "Quoting.Grains.csproj" };
    const files = "src/Quoting/Quoting.Grains/QuoteStreamGrain.cs,tests/Pricing.Grains.Tests/QuoteStreamGrainTests.cs";
    const source = fileDiff("a/src/Quoting/Quoting.Grains/QuoteStreamGrain.cs", "b/src/Quoting/Quoting.Grains/QuoteStreamGrain.cs", "@@ -7,0 +8,2 @@");
    const scopeOf = (test: string) => {
      const diffOfBoth = [source, test].join("\n");
      return mutationScopeOf(grains, withChangedLines(files, changedLinesOf(diffOfBoth), testsOnlyAddedToOf(diffOfBoth)));
    };

    assert.deepEqual(scopeOf(changedTest("QuoteStreamGrainTests.cs", addition)), { kind: "files", names: ["QuoteStreamGrain.cs{8..9}"] });
    assert.deepEqual(scopeOf(changedTest("QuoteStreamGrainTests.cs", change)), { kind: "files", names: ["QuoteStreamGrain.cs"] });
    const testAlone = changedTest("QuoteStreamGrainTests.cs", addition);
    assert.deepEqual(
      mutationScopeOf(grains, withChangedLines("tests/Pricing.Grains.Tests/QuoteStreamGrainTests.cs", changedLinesOf(testAlone), testsOnlyAddedToOf(testAlone))),
      { kind: "nothing" },
    );
  });
});

describe("the desk files a pull request mutates", () => {
  const strategies = "packages/desk-kit/src/quotes/strategies.ts";
  const changeOf = (path: string, hunk: string, before = `a/${path}`) => `diff --git a/${path} b/${path}\n--- ${before}\n+++ b/${path}\n${hunk}\n`;
  const sourceChange = changeOf(`web/${strategies}`, "@@ -4 +4,2 @@\n@@ -20,0 +22 @@");
  const mutated = (diff: string, changedFiles: string[], files = strategies) => deskFilesWithChangedLines(files, changedFiles, changedLinesOf(diff), testsOnlyAddedToOf(diff));

  it("are mutated on their changed lines only", () => {
    assert.equal(mutated(sourceChange, [`web/${strategies}`]), `${strategies}:4-5,${strategies}:22-22`);
  });

  it("stay on their changed lines when their test only receives new lines", () => {
    const test = "web/packages/desk-kit/src/quotes/strategies.test.ts";
    assert.equal(mutated(sourceChange + changeOf(test, "@@ -9,0 +10,3 @@"), [`web/${strategies}`, test]), `${strategies}:4-5,${strategies}:22-22`);
  });

  it("are mutated whole when a line of their test changes or goes away, or when the test is deleted", () => {
    const test = "web/packages/desk-kit/src/quotes/strategies.test.tsx";
    const deleted = `diff --git a/${test} b/${test}\n--- a/${test}\n+++ /dev/null\n@@ -1,9 +0,0 @@\n`;
    assert.equal(mutated(sourceChange + changeOf(test, "@@ -9 +9 @@"), [`web/${strategies}`, test]), strategies);
    assert.equal(mutated(sourceChange + deleted, [`web/${strategies}`, test]), strategies);
  });

  it("are mutated whole when only their test changes, or when no line of them is known", () => {
    const test = "web/packages/desk-kit/src/quotes/strategies.test.ts";
    assert.equal(mutated(changeOf(test, "@@ -9 +9 @@"), [test]), strategies);
    assert.equal(mutated("", [`web/${strategies}`]), strategies);
  });

  it("keep the whole desk and an empty scope as they are", () => {
    assert.equal(mutated(sourceChange, [], "*"), "*");
    assert.equal(mutated(sourceChange, [], ""), "");
  });
});
