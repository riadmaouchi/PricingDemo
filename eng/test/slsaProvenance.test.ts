import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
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

  it("prints one predicate per image", () => {
    const command = new URL("../slsaProvenanceCommand.ts", import.meta.url).pathname;

    const printed = JSON.parse(execFileSync(process.execPath, [command, JSON.stringify([gateway, { name: "web", baseImage: "", baseDigest: "" }]), "--registry", "r", "--tag", "t", "--source-digest", "d".repeat(64), "--invocation-id", "i", "--started-on", "s", "--finished-on", "f"], { encoding: "utf8" }));

    assert.deepEqual(Object.keys(printed), ["gateway", "web"]);
    assert.equal(printed.web.buildDefinition.externalParameters.image, "web");
  });
});

describe("ordinal order", () => {
  it("compares texts by code points", async () => {
    const { ordinal } = await import("../workspacePaths.ts");

    assert.deepEqual(["b", "a", "b", "C"].sort(ordinal), ["C", "a", "b", "b"]);
  });
});
