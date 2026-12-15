import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readdirSync, readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { builderId, provenancePredicate } from "../slsaProvenance.ts";

const gateway = { name: "gateway", baseImage: "mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-composite", baseDigest: `sha256:${"a".repeat(64)}` };
const run = { registry: "ghcr.io/pricing", tag: "1.4.0", sourceDigest: `sha256:${"b".repeat(64)}`, invocationId: "run-42", startedOn: "2026-11-29T10:00:00Z", finishedOn: "2026-11-29T10:20:00Z" };

describe("SLSA provenance", () => {
  it("names the builder, the parameters and the run", () => {
    const predicate = provenancePredicate(gateway, run);

    assert.equal(predicate.runDetails.builder.id, builderId);
    assert.deepEqual(predicate.buildDefinition.externalParameters, { registry: "ghcr.io/pricing", image: "gateway", tag: "1.4.0" });
    assert.deepEqual(predicate.runDetails.metadata, { invocationId: "run-42", startedOn: "2026-11-29T10:00:00Z", finishedOn: "2026-11-29T10:20:00Z" });
  });

  it("resolves the source and the base image with bare digests", () => {
    assert.deepEqual(provenancePredicate(gateway, run).buildDefinition.resolvedDependencies, [
      { uri: "pricing-platform-source", digest: { sha256: "b".repeat(64) } },
      { uri: "oci://mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-composite", digest: { sha256: "a".repeat(64) } },
    ]);
  });

  it("names a base without a recorded digest, and lists the source only without a known base", () => {
    assert.deepEqual(provenancePredicate({ name: "web", baseImage: "nginxinc/nginx-unprivileged:alpine-slim", baseDigest: "" }, run).buildDefinition.resolvedDependencies[1], {
      uri: "oci://nginxinc/nginx-unprivileged:alpine-slim",
    });
    assert.deepEqual(provenancePredicate({ name: "x" }, { ...run, sourceDigest: "c".repeat(64) }).buildDefinition.resolvedDependencies, [
      { uri: "pricing-platform-source", digest: { sha256: "c".repeat(64) } },
    ]);
  });

  it("writes one predicate file per image", () => {
    const output = mkdtempSync(join(tmpdir(), "provenance-"));
    const command = new URL("../slsaProvenanceCommand.ts", import.meta.url).pathname;

    execFileSync(process.execPath, [command, JSON.stringify([gateway, { name: "web", baseImage: "", baseDigest: "" }]), output, "--registry", "r", "--tag", "t", "--source-digest", "d".repeat(64), "--invocation-id", "i", "--started-on", "s", "--finished-on", "f"], { stdio: "pipe" });

    assert.deepEqual(readdirSync(output).sort(), ["gateway.provenance.json", "web.provenance.json"]);
    assert.equal(JSON.parse(readFileSync(join(output, "web.provenance.json"), "utf8")).buildDefinition.externalParameters.image, "web");
  });
});

describe("workspace paths", () => {
  it("keeps a path inside the working or temporary directory and refuses one outside", async () => {
    const { confinedPath, ordinal } = await import("../workspacePaths.ts");

    assert.equal(confinedPath("reports/a.json", [process.cwd()]), `${process.cwd()}/reports/a.json`);
    assert.equal(confinedPath("/work/reports/a.json", ["/work"]), "/work/reports/a.json");
    assert.equal(confinedPath("/work", ["/work"]), "/work");
    assert.throws(() => confinedPath("/work/../etc/passwd", ["/work"]), /outside the working directory/);
    assert.throws(() => confinedPath("/workshop/a", ["/work"]), /outside/);
    assert.deepEqual(["b", "a", "b", "C"].sort(ordinal), ["C", "a", "b", "b"]);
  });
});
