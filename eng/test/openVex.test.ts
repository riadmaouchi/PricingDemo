import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { type Assessment, documentOf, findingsOf, imagePurl, openVexContext, staleAssessments, type TrivyReport, validated } from "../openVex.ts";

const digest = `sha256:${"d".repeat(64)}`;
const reference = `registry.localtest.me:5001/pricing/gateway:c-123@${digest}`;
const vulnerability = (identifier: string, packageName: string, fixed = "") => ({
  VulnerabilityID: identifier,
  PkgName: packageName,
  InstalledVersion: "1.0",
  FixedVersion: fixed,
  Severity: "MEDIUM",
  PkgIdentifier: { PURL: `pkg:deb/ubuntu/${packageName}@1.0` },
});
const report = (...vulnerabilities: ReturnType<typeof vulnerability>[]): TrivyReport => ({ Results: [{ Vulnerabilities: vulnerabilities }, {}] });
const notAffected: Assessment = {
  vulnerability: "CVE-2026-1",
  package: "libsqlite3",
  images: ["gateway"],
  status: "not_affected",
  justification: "vulnerable_code_not_in_execute_path",
  impactStatement: "The service never opens an SQLite database.",
};

describe("OpenVEX documents", () => {
  it("names an image by its digest and repository without its tag", () => {
    assert.equal(imagePurl(reference), `pkg:oci/gateway@sha256%3A${"d".repeat(64)}?repository_url=registry.localtest.me%3A5001/pricing/gateway`);
    assert.equal(imagePurl(`gateway@${digest}`), `pkg:oci/gateway@sha256%3A${"d".repeat(64)}?repository_url=gateway`);
  });

  it("states a fixable finding as affected with its update, an unfixed one as under investigation", () => {
    const vex = documentOf("gateway", reference, report(vulnerability("CVE-2026-2", "openssl", "3.0.2"), vulnerability("CVE-2026-3", "zlib")), [], "2026-12-02T10:00:00Z");

    assert.equal(vex["@context"], openVexContext);
    const [fixable, unfixed] = vex.statements;
    assert.equal(fixable?.vulnerability.name, "CVE-2026-2");
    assert.equal(fixable?.status, "affected");
    assert.match(fixable?.action_statement ?? "", /3\.0\.2/);
    assert.deepEqual(fixable?.products, [{ "@id": imagePurl(reference), subcomponents: [{ "@id": "pkg:deb/ubuntu/openssl@1.0" }] }]);
    assert.equal(unfixed?.status, "under_investigation");
    assert.equal(unfixed?.action_statement, undefined);
    assert.ok(vex.statements.every((entry) => entry.timestamp === "2026-12-02T10:00:00Z"));
  });

  it("lets a written assessment decide only for the images it names", () => {
    const findings = report(vulnerability("CVE-2026-1", "libsqlite3"));

    const gateway = documentOf("gateway", reference, findings, [notAffected], "t").statements[0];
    const silo = documentOf("silo", reference.replace("gateway", "silo"), findings, [notAffected], "t").statements[0];

    assert.deepEqual([gateway?.status, gateway?.justification, gateway?.impact_statement], ["not_affected", "vulnerable_code_not_in_execute_path", "The service never opens an SQLite database."]);
    assert.equal(silo?.status, "under_investigation");
    assert.equal(documentOf("gateway", reference, findings, [{ ...notAffected, status: "affected", actionStatement: "Rebuilt tonight." }], "t").statements[0]?.action_statement, "Rebuilt tonight.");
  });

  it("gives the same document for the same inputs and states a finding reported twice once", () => {
    const findings = report(vulnerability("CVE-2026-3", "zlib"), vulnerability("CVE-2026-3", "zlib"));

    const first = documentOf("gateway", reference, findings, [], "t");

    assert.deepEqual(first, documentOf("gateway", reference, findings, [], "t"));
    assert.equal(first.statements.length, 1);
    assert.equal(findingsOf({ Results: null }).length, 0);
    assert.equal(findingsOf({ Results: [{ Vulnerabilities: [{ VulnerabilityID: "CVE-1", PkgName: "x" }] }] })[0]?.package, "pkg:generic/x@");
  });

  for (const refused of [{ ...notAffected, justification: "we checked" }, { ...notAffected, impactStatement: "" }, { ...notAffected, status: "affected" }, { ...notAffected, status: "fixed" }, { ...notAffected, images: [] }]) {
    it(`refuses an assessment without its reasons (${JSON.stringify(refused).slice(0, 60)})`, () => {
      assert.throws(() => validated([refused]));
    });
  }

  it("finds an assessment no finding matches any more", () => {
    assert.deepEqual(staleAssessments([notAffected], new Map([["gateway", findingsOf(report(vulnerability("CVE-2026-1", "libsqlite3")))]])), []);
    assert.deepEqual(staleAssessments([notAffected], new Map([["gateway", findingsOf(report())]])), ["CVE-2026-1 in libsqlite3 of gateway"]);
    assert.deepEqual(staleAssessments([notAffected], new Map([["silo", []]])), []);
  });

  it("writes one document per image, validates the assessments and fails on a stale one", () => {
    const directory = mkdtempSync(join(tmpdir(), "vex-"));
    const gatewayReport = join(directory, "gateway.json");
    writeFileSync(gatewayReport, JSON.stringify(report(vulnerability("CVE-2026-3", "zlib"))));
    const images = JSON.stringify([{ name: "gateway", reference, report: gatewayReport }]);
    const empty = join(directory, "empty.json");
    writeFileSync(empty, JSON.stringify({ assessments: [] }));
    const stale = join(directory, "stale.json");
    writeFileSync(stale, JSON.stringify({ assessments: [notAffected] }));
    const command = new URL("../openVexCommand.ts", import.meta.url).pathname;

    const written = spawnSync(process.execPath, [command, images, empty, join(directory, "vex"), "--timestamp", "t"], { encoding: "utf8" });
    const refused = spawnSync(process.execPath, [command, images, stale, join(directory, "refused"), "--timestamp", "t"], { encoding: "utf8" });

    assert.equal(written.status, 0);
    assert.equal(JSON.parse(readFileSync(join(directory, "vex", "gateway.openvex.json"), "utf8")).statements[0].vulnerability.name, "CVE-2026-3");
    assert.equal(refused.status, 1);
    assert.match(refused.stderr, /CVE-2026-1 in libsqlite3 of gateway/);
    assert.equal(existsSync(join(directory, "refused")), false);
    assert.equal(spawnSync(process.execPath, [command, "--validate", empty]).status, 0);
  });
});
