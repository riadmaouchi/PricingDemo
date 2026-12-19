import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { reproducibilityVerdict } from "../src/reproducibility.ts";

describe("reproducible service builds", () => {
  it("passes when every service published twice gives the same content", () => {
    assert.deepEqual(reproducibilityVerdict([{ name: "gateway", digests: ["sha256:a", "sha256:a"] }]), {
      passed: true,
      report: "1 service(s) published twice from the same commit with the same content",
    });
  });

  it("names the services whose two builds differ", () => {
    const verdict = reproducibilityVerdict([
      { name: "gateway", digests: ["sha256:a", "sha256:a"] },
      { name: "positions-api", digests: ["sha256:b", "sha256:c"] },
    ]);

    assert.equal(verdict.passed, false);
    assert.match(verdict.report, /not reproducible\):\n- positions-api: sha256:b \/ sha256:c$/);
  });
});
