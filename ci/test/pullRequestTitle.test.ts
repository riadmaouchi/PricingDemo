import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { describe, it } from "node:test";
import { verdictMessage, verdictOf } from "../plan/pullRequestTitle.ts";

describe("pull request title", () => {
  it("reads the type, the scope and the version bump of a Conventional Commits title", () => {
    assert.deepEqual(verdictOf("feat(desk): show the forward of each expiry"), { valid: true, type: "feat", scope: "desk", breaking: false, bump: "minor", problems: [] });
    assert.equal(verdictOf("fix(quoting): refuse a hit on a stale market").bump, "patch");
    assert.equal(verdictOf("deps: upgrade the NuGet packages to their latest patch releases").bump, "patch");
    assert.equal(verdictOf("ci: run the Coyote scenarios in parallel").bump, "none");
    assert.equal(verdictOf("  docs(deploy): describe the release job  ").valid, true);
    assert.equal(verdictOf("feat(market-history): keep every venue spot tick").scope, "market-history");
  });

  it("makes a breaking change a major bump, and refuses one on a change that ships nothing", () => {
    assert.deepEqual(verdictOf("feat(gateway)!: remove the anonymous favourites endpoint"), {
      valid: true,
      type: "feat",
      scope: "gateway",
      breaking: true,
      bump: "major",
      problems: [],
    });
    assert.equal(verdictOf("fix!: rename the trade executed event field").bump, "major");
    assert.deepEqual(verdictOf("docs!: rewrite the glossary").problems, ['a "docs" change ships nothing, so it cannot break a published contract']);
  });

  it("refuses a prose title, an unknown type, an unknown scope and a capitalised or punctuated description", () => {
    assert.equal(verdictOf("Move Node.js to 26.15.0").valid, false);
    assert.match(verdictOf("Move Node.js to 26.15.0").problems.join("\n"), /type\(scope\): description/);
    assert.match(verdictOf("feature(desk): show the forward").problems.join("\n"), /"feature" is not a release type/);
    assert.match(verdictOf("feat(frontend): show the forward").problems.join("\n"), /"frontend" is not a scope/);
    assert.match(verdictOf("feat(desk): Show the forward").problems.join("\n"), /lower case/);
    assert.match(verdictOf("feat(desk): show the forward.").problems.join("\n"), /full stop/);
    assert.equal(verdictOf("feat(desk):show the forward").valid, false);
    assert.equal(verdictOf("feat(Desk): show the forward").valid, false);
    assert.equal(verdictOf("").valid, false);
  });

  it("explains the verdict in one message", () => {
    assert.equal(verdictMessage("feat(desk)!: drop the legacy board", verdictOf("feat(desk)!: drop the legacy board")), '"feat(desk)!: drop the legacy board" is a breaking feat change: version bump major');
    assert.equal(verdictMessage("ci: cache the engine", verdictOf("ci: cache the engine")), '"ci: cache the engine" is a ci change: version bump none');
    assert.match(verdictMessage("Move Node.js", verdictOf("Move Node.js")), /^"Move Node.js" is not a Conventional Commits title:\n- /);
  });

  it("fails the command on a prose title and passes it on a Conventional Commits title", () => {
    const command = new URL("../plan/pullRequestTitleCommand.ts", import.meta.url).pathname;
    const run = (title: string) => {
      try {
        return { output: execFileSync(process.execPath, [command], { env: { ...process.env, PULL_REQUEST_TITLE: title } }).toString(), failed: false };
      } catch (failure) {
        return { output: String((failure as { stdout: Buffer }).stdout), failed: true };
      }
    };

    assert.deepEqual(run("ci: check the title of every pull request").failed, false);
    assert.equal(run("Check the title of every pull request").failed, true);
  });
});
