import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  applicationsToSynchronise,
  applicationsWithFailedSynchronisation,
  everyApplicationSyncedOn,
  forcedSynchronisation,
  imagesToBuild,
  imageTagsYaml,
  isNativeAot,
  runningOperations,
  runtimeIdentifierOf,
  servicesDeclaredOnTheBuiltTags,
  stageTimingLine,
} from "../workstationDelivery.ts";

const fingerprints = [
  { repository: "gateway", valuesKey: "gateway", tag: "c-1" },
  { repository: "web", valuesKey: "web", tag: "c-2" },
  { repository: "dotnet-profiler", valuesKey: "dotnetProfiler", tag: "c-3" },
];
const application = (name: string, syncStatus: string, revision: string, operationPhase = "Succeeded") => ({ name, syncStatus, revision, operationPhase });

describe("workstation delivery", () => {
  it("builds for the architecture of the Mac", () => {
    assert.equal(runtimeIdentifierOf("arm64"), "linux-arm64");
    assert.equal(runtimeIdentifierOf("aarch64"), "linux-arm64");
    assert.equal(runtimeIdentifierOf("x86_64"), "linux-x64");
  });

  it("builds only the images the registry lacks, and the profiler only when profiling is on", () => {
    const built = (repository: string, tag: string) => repository === "web" && tag === "c-2";

    assert.deepEqual(imagesToBuild(fingerprints, built, false).map((image) => image.repository), ["gateway"]);
    assert.deepEqual(imagesToBuild(fingerprints, built, true).map((image) => image.repository), ["gateway", "dotnet-profiler"]);
  });

  it("writes the image tags the chart reads", () => {
    assert.equal(imageTagsYaml(fingerprints), "imageTags:\n  gateway: c-1\n  web: c-2\n  dotnetProfiler: c-3\n");
  });

  it("knows the services run the built images once every platform image is on its built tag", () => {
    assert.ok(servicesDeclaredOnTheBuiltTags(["pricing-registry:5000/pricing/gateway:c-1", "pricing-registry:5000/pricing/web:c-2", "valkey/valkey:8.1"], fingerprints));
    assert.ok(!servicesDeclaredOnTheBuiltTags(["pricing-registry:5000/pricing/gateway:c-0"], fingerprints));
    assert.ok(!servicesDeclaredOnTheBuiltTags(["valkey/valkey:8.1"], fingerprints));
  });

  it("follows the Argo CD applications to the published revision", () => {
    const applications = [application("a", "Synced", "sha256:1"), application("b", "OutOfSync", "sha256:0", "Failed"), application("c", "OutOfSync", "sha256:0", "Running")];

    assert.ok(!everyApplicationSyncedOn(applications, "sha256:1"));
    assert.ok(everyApplicationSyncedOn([application("a", "Synced", "sha256:1")], "sha256:1"));
    assert.deepEqual(applicationsToSynchronise(applications), ["b"]);
    assert.deepEqual(applicationsWithFailedSynchronisation(applications), ["b"]);
    assert.deepEqual(runningOperations(applications), ["c"]);
  });

  it("formats the duration of a stage and recognises a Native AOT project", () => {
    assert.equal(stageTimingLine(42.4, "Building web"), "   42s  Building web\n");
    assert.ok(isNativeAot("<PropertyGroup><PublishAot>true</PublishAot></PropertyGroup>"));
    assert.ok(!isNativeAot("<PropertyGroup></PropertyGroup>"));
  });

  it("forces a synchronisation with hooks and server-side apply, which large CRDs need", () => {
    assert.deepEqual(JSON.parse(forcedSynchronisation).operation.sync, { syncOptions: ["ServerSideApply=true", "SkipDryRunOnMissingResource=true", "CreateNamespace=true"], syncStrategy: { hook: {} } });
  });
});
