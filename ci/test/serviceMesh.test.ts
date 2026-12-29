import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmodSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { delimiter, join } from "node:path";
import { describe, it } from "node:test";
import { everyMeasureIsStillRead, nodeWhoseMountsReachItsAgents, onlyTheMeshEnters } from "../src/serviceMesh.ts";

function playedWith(kubectl: string, script: string): { status: number | null; output: string } {
  const directory = mkdtempSync(join(tmpdir(), "service-mesh-"));
  const command = (name: string, body: string) => {
    writeFileSync(join(directory, name), `#!/bin/sh\n${body}\n`);
    chmodSync(join(directory, name), 0o755);
  };
  command("sleep", "exit 0");
  command("kubectl", kubectl);
  try {
    const run = spawnSync("sh", ["-c", script], { encoding: "utf8", env: { ...process.env, PATH: `${directory}${delimiter}${process.env.PATH}` }, timeout: 30_000 });
    return { status: run.status, output: run.stdout };
  } finally {
    rmSync(directory, { recursive: true, force: true });
  }
}

const callsEndingWith = (member: string, stranger: string) => `case "$*" in *"get pod caller-of-the-mesh"*) printf '${member}' ;; *"get pod stranger-to-the-mesh"*) printf '${stranger}' ;; *logs*) echo "log of $*" ;; esac`;

describe("service mesh", () => {
  it("is satisfied when a caller of the mesh gets in and a stranger is cut off", () => {
    for (const cutOff of ["52", "56"]) {
      const { status, output } = playedWith(callsEndingWith("0", cutOff), onlyTheMeshEnters());

      assert.equal(status, 0);
      assert.match(output, /refuses a stranger/);
    }
  });

  it("fails when a stranger gets in, or fails for a reason that proves nothing", () => {
    for (const code of ["0", "6", "28", ""]) {
      const { status, output } = playedWith(callsEndingWith("0", code), onlyTheMeshEnters());

      assert.equal(status, 1);
      assert.match(output, new RegExp(`was not refused by it: curl ended with ${code || "none"}`));
      assert.match(output, /log of .*ztunnel/);
    }
  });

  it("fails when the callers of the mesh are refused too", () => {
    const { status, output } = playedWith(callsEndingWith("56", "56"), onlyTheMeshEnters());

    assert.equal(status, 1);
    assert.match(output, /a caller of the mesh did not reach the gateway: curl ended with 56/);
  });

  it("waits for Prometheus to read every target, and names them when it does not", () => {
    assert.equal(playedWith(`echo '{"result":[{"value":[1,"9"]}]}'`, everyMeasureIsStillRead()).status, 0);

    const { status, output } = playedWith(`echo '{"result":[]}'`, everyMeasureIsStillRead());
    assert.equal(status, 1);
    assert.match(output, /does not reach every target/);
  });

  it("shares the mounts of the node before the server starts, for the agent that enters the network of each pod", () => {
    assert.deepEqual(nodeWhoseMountsReachItsAgents("exec k3s server").split("\n"), ["mount --make-rshared /", "exec k3s server"]);
  });
});
