import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { clusterApiUpgradeCommands, daggerCallOf, keptAwake } from "../workstationTasks.ts";

describe("workstation tasks", () => {
  it("runs the integration tests of one project, or of every project when none is named", () => {
    assert.deepEqual(daggerCallOf("integration-tests", "Gateway.IntegrationTests"), ["call", "integration-tests", "--with-own-docker-engine", "--only-project=Gateway.IntegrationTests"]);
    assert.deepEqual(daggerCallOf("integration-tests", undefined), ["call", "integration-tests", "--with-own-docker-engine", "--only-project="]);
  });

  it("runs one check group as its GitHub job does, and asks for the group when it is missing", () => {
    assert.deepEqual(daggerCallOf("check-group", "static"), ["call", "check-group", "--group=static", "--desk-mutation=false"]);
    assert.throws(() => daggerCallOf("check-group", ""), /name the check group/);
    assert.throws(() => daggerCallOf("check-group", undefined), /name the check group/);
  });

  it("keeps a Mac awake for a long run and runs the command as it is elsewhere", () => {
    const dagger = { tool: "dagger", args: ["call", "check-group"] };

    assert.deepEqual(keptAwake("darwin", dagger), { tool: "caffeinate", args: ["-s", "-i", "dagger", "call", "check-group"] });
    assert.deepEqual(keptAwake("linux", dagger), dagger);
  });

  it("plans the Cluster API upgrade, and applies it only when asked", () => {
    assert.deepEqual(clusterApiUpgradeCommands(false), [{ tool: "clusterctl", args: ["upgrade", "plan"] }]);
    assert.deepEqual(clusterApiUpgradeCommands(true).map((command) => command.args.join(" ")), ["upgrade plan", "upgrade apply --contract v1beta2"]);
  });
});
