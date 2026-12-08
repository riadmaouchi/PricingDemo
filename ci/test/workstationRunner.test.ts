import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { runnerArchiveUrl, runnerCommandOf, runnerEnvironment, runnerNames } from "../src/workstationRunner.ts";

describe("workstation runner", () => {
  it("downloads the macOS arm64 runner of the pinned version", () => {
    assert.equal(runnerArchiveUrl("2.338.2"), "https://github.com/actions/runner/releases/download/v2.338.2/actions-runner-osx-arm64-2.338.2.tar.gz");
  });

  it("puts the mise tools first on the path of the jobs", () => {
    assert.equal(runnerEnvironment("/usr/bin:/bin", "/Users/trader"), "PATH=/Users/trader/.local/share/mise/shims:/opt/homebrew/bin:/usr/bin:/bin\nDAGGER_NO_NAG=1\nDO_NOT_TRACK=1\n");
  });

  it("accepts only the commands it knows", () => {
    assert.equal(runnerCommandOf("install"), "install");
    assert.equal(runnerCommandOf("status"), "status");
    assert.throws(() => runnerCommandOf("restart"), /usage: mise run ci:runner install\|start\|stop\|status\|remove/);
    assert.throws(() => runnerCommandOf(undefined), /usage/);
  });

  it("names each runner of the Mac after the label the jobs ask for", () => {
    assert.deepEqual(runnerNames(2), ["pricing-workstation-1", "pricing-workstation-2"]);
  });
});
