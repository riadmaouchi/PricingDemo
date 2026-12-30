import assert from "node:assert/strict";
import { chmodSync, copyFileSync, mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { basename, delimiter, dirname, join } from "node:path";
import { describe, it } from "node:test";
import { installedTool, trustedDirectories } from "../installedTools.ts";

describe("installed tools", () => {
  it("keeps only the absolute directories of PATH that pass the trust check", () => {
    assert.deepEqual(trustedDirectories(["/usr/bin", "relative/bin", "", "/tmp/anyone", "/opt/tools"].join(delimiter), (directory) => directory !== "/tmp/anyone"), ["/usr/bin", "/opt/tools"]);
  });

  it("finds a tool in a directory only its owner can write, and never in one everybody can", (context) => {
    const runtime = basename(process.execPath);
    const everybody = mkdtempSync(join(tmpdir(), "everybody-"));
    context.after(() => rmSync(everybody, { recursive: true }));
    copyFileSync(process.execPath, join(everybody, runtime));
    chmodSync(everybody, 0o777);

    assert.equal(installedTool(runtime, [everybody, dirname(process.execPath)].join(delimiter)), process.execPath);
    assert.throws(() => installedTool(runtime, everybody), /not installed in a directory of PATH that only its owner can write/);
    assert.equal(installedTool(process.execPath, ""), process.execPath);
    assert.throws(() => installedTool("no-such-tool-anywhere", dirname(process.execPath)), /no-such-tool-anywhere/);
  });
});
