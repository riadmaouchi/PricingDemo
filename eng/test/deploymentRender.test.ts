import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { deploymentEnvironmentNamed, differingFiles, isDeliveredByArgoCd, releaseListArguments, stateValueArguments, templateArguments, withCertificatesIssuedByCertManager } from "../deploymentRender.ts";

const workstation = { environment: "workstation", monitoringOn: true, profilingOn: true, assistantOn: true };

describe("deployment rendering", () => {
  it("passes the delivered image tags and the workstation choices as state values", () => {
    assert.deepEqual(stateValueArguments({ ...workstation, imageTag: "c-1", imageTagsFile: "/tags.yaml" }), [
      "--state-values-set", "imageTag=c-1", "--state-values-file", "/tags.yaml", "--state-values-set", "components.monitoring=true", "--state-values-set", "components.profiling=true",
      "--state-values-set", "simulatedAssistant=true",
    ]);
    assert.deepEqual(stateValueArguments({ ...workstation, environment: "staging" }), []);
    assert.deepEqual(stateValueArguments({ ...workstation, monitoringOn: false, profilingOn: false, assistantOn: false }), []);
  });

  it("lists the releases and renders one directory per release with the API versions the charts need", () => {
    const choices = { environment: "local", monitoringOn: false, profilingOn: false, assistantOn: false };

    assert.deepEqual(releaseListArguments(choices), ["--environment", "local", "list", "--output", "json"]);
    const template = templateArguments(choices, "/out");
    assert.deepEqual(template.slice(0, 9), ["--environment", "local", "--quiet", "template", "--include-crds", "--output-dir", "/out", "--output-dir-template", "{{ .OutputDir }}/{{ .Release.Name }}"]);
    assert.equal(template.at(-1), "--api-versions monitoring.coreos.com/v1 --api-versions gateway.networking.k8s.io/v1 --api-versions postgresql.cnpg.io/v1 --api-versions external-secrets.io/v1");
  });

  it("replaces the random rollme annotation of chaos-mesh, keeping its indentation", () => {
    assert.equal(withCertificatesIssuedByCertManager('metadata:\n  annotations:\n    rollme: "AbC12"\n  name: x\n'), 'metadata:\n  annotations:\n    rollme: "certificates-issued-by-cert-manager"\n  name: x\n');
  });

  it("names the files that differ between two renders", () => {
    assert.deepEqual(differingFiles(new Map([["a.yaml", "1"], ["b.yaml", "2"], ["c.yaml", "3"]]), new Map([["a.yaml", "1"], ["b.yaml", "changed"], ["d.yaml", "4"]])), ["b.yaml", "c.yaml", "d.yaml"]);
  });

  it("tells the environments Argo CD delivers from those Helmfile installs itself", () => {
    assert.deepEqual(["local", "workstation", "staging", "sandbox", "production"].filter(isDeliveredByArgoCd), ["workstation", "staging", "production"]);
  });

  it("knows the five deployment environments and refuses any other name", () => {
    assert.equal(deploymentEnvironmentNamed("staging"), "staging");
    assert.throws(() => deploymentEnvironmentNamed("../etc"), /unknown environment \.\.\/etc: local, workstation, staging, sandbox, production/);
  });
});
