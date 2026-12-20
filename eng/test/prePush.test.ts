import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { comparedFrom, hookScriptOf, isDeletion, pushedRefsOf, quickChecksOf, refusalOf } from "../prePush.ts";

const zeros = "0000000000000000000000000000000000000000";

describe("pre-push hook", () => {
  it("reads the refs git pushes, one per line, ignoring blank lines", () => {
    assert.deepEqual(pushedRefsOf(`refs/heads/feat a1 refs/heads/feat ${zeros}\n\n`), [
      { localRef: "refs/heads/feat", localSha: "a1", remoteRef: "refs/heads/feat", remoteSha: zeros },
    ]);
  });

  it("refuses a push to main, a deletion of main included, and lets any branch go", () => {
    assert.match(refusalOf(pushedRefsOf("refs/heads/feat a1 refs/heads/main b2")) ?? "", /pull requests only/);
    assert.match(refusalOf(pushedRefsOf(`(delete) ${zeros} refs/heads/main b2`)) ?? "", /pull requests only/);
    assert.equal(refusalOf(pushedRefsOf("refs/heads/feat a1 refs/heads/feat b2")), null);
    assert.equal(refusalOf(pushedRefsOf("refs/heads/feat a1 refs/heads/main-notes b2")), null);
  });

  it("compares a branch with what the remote holds, a new branch with nothing known, and checks nothing for a deletion", () => {
    const [created] = pushedRefsOf(`refs/heads/feat a1 refs/heads/feat ${zeros}`);
    const [updated] = pushedRefsOf("refs/heads/feat a1 refs/heads/feat b2");
    const [deleted] = pushedRefsOf(`(delete) ${zeros} refs/heads/feat b2`);
    assert.equal(created && comparedFrom(created), null);
    assert.equal(updated && comparedFrom(updated), "b2");
    assert.equal(deleted && isDeletion(deleted), true);
    assert.equal(updated && isDeletion(updated), false);
  });

  it("lints and type-checks the desk when it changed, and checks the layout of the changed C# files only", () => {
    assert.deepEqual(
      quickChecksOf(["web/src/a.tsx", "src/Gateway/Gateway/Program.cs", "docs/desk.md", "src/X/X.csproj"]).map((check) => [check.name, check.args.at(-1)]),
      [
        ["desk lint", "."],
        ["desk types", "."],
        ["C# layout", "src/Gateway/Gateway/Program.cs"],
      ],
    );
    assert.deepEqual(quickChecksOf(["docs/desk.md", "web/README.md", "mise.toml"]), []);
    assert.deepEqual(quickChecksOf(["web/src/styles.css"]).map((check) => check.name), ["desk lint", "desk types"]);
  });

  it("writes a hook that runs the command with the arguments git gives", () => {
    assert.equal(hookScriptOf("/repo/eng/prePushCommand.ts"), '#!/bin/sh\nexec node "/repo/eng/prePushCommand.ts" "$@"\n');
  });
});
