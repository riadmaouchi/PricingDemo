import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { describe, it } from "node:test";
import { withAnExitCodeDaggerKeeps } from "../src/exitCodes.ts";

function run(command: string[]) {
  const [program, ...options] = withAnExitCodeDaggerKeeps(command);
  assert.ok(program);
  const { status, stdout } = spawnSync(program, options, { encoding: "utf8" });
  return { status, stdout };
}

describe("exit code Dagger keeps", () => {
  it("turns the code of an interrupted program, which fails the call even with ANY, into an ordinary failure", () => {
    for (const code of [1, 130, 134, 143]) {
      assert.equal(run(["node", "-e", `process.exit(${code})`]).status, 1, `${code}`);
    }
    assert.equal(run(["node", "-e", "process.kill(process.pid, 'SIGINT'); setTimeout(() => {}, 5000)"]).status, 1);
  });

  it("keeps a success, its output and its options as they are", () => {
    assert.deepEqual(run(["node", "-e", "console.log(process.argv[1])", "two words $HOME"]), { status: 0, stdout: "two words $HOME\n" });
  });
});
