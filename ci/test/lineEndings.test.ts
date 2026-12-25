import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { carriesCarriageReturn, filesWithCarriageReturns, isBinaryPath, lineEndingsVerdict } from "../src/lineEndings.ts";

describe("line endings", () => {
  const root = mkdtempSync(join(tmpdir(), "line-endings-"));
  after(() => rmSync(root, { recursive: true, force: true }));

  it("reads a carriage return anywhere in a file", () => {
    assert.equal(carriesCarriageReturn(Buffer.from("set -e\r\necho ok\n")), true);
    assert.equal(carriesCarriageReturn(Buffer.from("set -e\necho ok\n")), false);
  });

  it("leaves images and archives alone, whatever their bytes", () => {
    assert.equal(isBinaryPath("e2e/visual.spec.ts-snapshots/chain.PNG"), true);
    assert.equal(isBinaryPath("deploy/helm/pricing-platform/charts/nats.tgz"), true);
    assert.equal(isBinaryPath("desktop/app/icons/icon.icns"), true);
    assert.equal(isBinaryPath("eng/workstation-tooling.sh"), false);
    assert.equal(isBinaryPath("deploy/keycloak/Dockerfile"), false);
  });

  it("names every text file with a carriage return, sorted, and skips dependencies and build output", () => {
    mkdirSync(join(root, "eng"));
    mkdirSync(join(root, "web/node_modules/left-pad"), { recursive: true });
    mkdirSync(join(root, "src/Api/obj"), { recursive: true });
    writeFileSync(join(root, "eng/tooling.sh"), "set -e\r\n");
    writeFileSync(join(root, "Dockerfile"), "FROM scratch\r\n");
    writeFileSync(join(root, "README.md"), "# fine\n");
    writeFileSync(join(root, "snapshot.png"), Buffer.from([0x89, 0x0d, 0x0a]));
    writeFileSync(join(root, "web/node_modules/left-pad/index.js"), "x\r\n");
    writeFileSync(join(root, "src/Api/obj/generated.cs"), "x\r\n");

    assert.deepEqual(filesWithCarriageReturns(root), ["Dockerfile", join("eng", "tooling.sh")]);
  });

  it("passes a clean tree and lists the files to convert otherwise", () => {
    assert.deepEqual(lineEndingsVerdict([]), { passed: true, report: "every text file ends its lines with LF" });
    const failed = lineEndingsVerdict(["Dockerfile"]);
    assert.equal(failed.passed, false);
    assert.ok(failed.report.endsWith("convert to LF:\nDockerfile"));
  });
});
