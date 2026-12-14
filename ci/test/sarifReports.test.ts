import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { mergedSarif } from "../src/sarifReports.ts";

const run = (tool: string, ruleId: string) => ({ tool: { driver: { name: tool } }, results: [{ ruleId, message: { text: "finding" } }] });
const log = (...runs: object[]) => JSON.stringify({ version: "2.1.0", runs });

describe("SARIF reports", () => {
  it("merges the runs of every scanner of a group, each under its own category", () => {
    const merged = JSON.parse(mergedSarif([
      { name: "semgrep", sarif: log(run("Semgrep", "csharp.lang.security")) },
      { name: "gitleaks", sarif: log(run("gitleaks", "generic-api-key")) },
    ])!);

    assert.equal(merged.version, "2.1.0");
    assert.deepEqual(merged.runs.map((merged: { automationDetails: { id: string } }) => merged.automationDetails.id), ["semgrep/", "gitleaks/"]);
    assert.deepEqual(merged.runs.map((merged: { tool: { driver: { name: string } } }) => merged.tool.driver.name), ["Semgrep", "gitleaks"]);
  });

  it("gives each run of one report its own category, so two images scanned by the same tool never collide", () => {
    const merged = JSON.parse(mergedSarif([{ name: "trivy-gateway", sarif: log(run("Trivy", "CVE-1"), run("Trivy", "CVE-2")) }])!);

    assert.deepEqual(merged.runs.map((merged: { automationDetails: { id: string } }) => merged.automationDetails.id), ["trivy-gateway/", "trivy-gateway-2/"]);
  });

  it("writes nothing when no scanner reported a run", () => {
    assert.equal(mergedSarif([]), undefined);
    assert.equal(mergedSarif([{ name: "empty", sarif: log() }]), undefined);
  });
});
