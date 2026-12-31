import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { parse, parseAllDocuments } from "yaml";
import { applicationFor, continuousDeliveryManifests, labelsOf, mergedInto, platformApplicationsValues, workstationArgoCdValues } from "../platformApplications.ts";

const release = (name: string, labels = "") => ({ name, namespace: "monitoring", labels, installed: true });

describe("platform applications", () => {
  it("removes an application's resources with its release", () => {
    const application = applicationFor(release("kube-prometheus-stack"), "oci://registry/pricing/platform-deployment", "local");

    assert.deepEqual(application.finalizers, ["resources-finalizer.argocd.argoproj.io/foreground"]);
    assert.deepEqual(application.syncPolicy.automated, { prune: true, selfHeal: true });
    assert.deepEqual(application.source, { repoURL: "oci://registry/pricing/platform-deployment", targetRevision: "local", path: "kube-prometheus-stack", directory: { recurse: true } });
  });

  it("gives a privileged namespace to a release whose agents need the host", () => {
    assert.deepEqual(applicationFor(release("otel-collector", "podSecurity:privileged,team:platform"), "oci://registry", "local").syncPolicy.managedNamespaceMetadata, { labels: { "pod-security.kubernetes.io/enforce": "privileged" } });
    assert.equal(applicationFor(release("gateway"), "oci://registry", "local").syncPolicy.managedNamespaceMetadata, undefined);
    assert.deepEqual(labelsOf(release("x", "a:b:c,broken,d:e")), { a: "b:c", d: "e" });
  });

  it("declares one application per installed release in one project", () => {
    const values = platformApplicationsValues([release("gateway"), { ...release("absent"), installed: false }], "oci://r", "local");

    assert.deepEqual(Object.keys(values.applications), ["gateway"]);
    assert.deepEqual(values.projects["pricing-platform"].sourceRepos, ["oci://r"]);
  });

  it("merges the workstation values into the Argo CD values and reads the deployment from the local registry", () => {
    const base = { configs: { params: { a: "1" }, cm: {}, cmp: { plugin: true } }, repoServer: { replicas: 2, extraContainers: [1], volumes: [2] } };

    const values = workstationArgoCdValues(base, { configs: { params: { "controller.diff.server.side": "false" } }, repoServer: { replicas: 1 } }, "oci://pricing-registry:5000/pricing/platform-deployment");

    assert.deepEqual(values, {
      configs: {
        params: { a: "1", "controller.diff.server.side": "false", "controller.repo.server.timeout.seconds": "600" },
        cm: { "timeout.reconciliation": "600s" },
        repositories: { "pricing-platform-deployment": { url: "oci://pricing-registry:5000/pricing/platform-deployment", type: "oci", name: "pricing-platform-deployment", insecureOCIForceHttp: "true" } },
      },
      repoServer: { replicas: 1 },
    });
    assert.deepEqual(base.repoServer.extraContainers, [1]);
    assert.deepEqual(mergedInto({ list: [1], keep: 1 }, { list: [2] }), { list: [2], keep: 1 });
  });

  it("merges values without changing what it was given nor what every object inherits", () => {
    const target = { server: { replicas: 1, port: 80 } };

    const merged = mergedInto(target, JSON.parse('{"server":{"replicas":2},"__proto__":{"polluted":true},"constructor":{"prototype":{"polluted":true}}}'));

    assert.deepEqual(merged.server, { replicas: 2, port: 80 });
    assert.deepEqual(target, { server: { replicas: 1, port: 80 } });
    assert.equal(({} as { polluted?: boolean }).polluted, undefined);
  });

  it("fills the two Helm chart proxies with the Argo CD values and the platform applications", () => {
    const manifests = continuousDeliveryManifests({
      manifestsYaml: "kind: HelmChartProxy\nspec:\n  valuesTemplate: ARGO_CD_VALUES\n---\nkind: HelmChartProxy\nspec:\n  valuesTemplate: PLATFORM_APPLICATIONS\n---\nkind: HelmChartProxy\nspec:\n  valuesTemplate: kept\n",
      argoCdValuesYaml: "configs:\n  params: {}\nrepoServer: {}\n",
      workstationOverridesYaml: "dex:\n  enabled: false\n",
      releases: [release("gateway")],
      deploymentRepository: "oci://r",
      revision: "local",
    });

    const [argoCd, applications, kept] = parseAllDocuments(manifests).map((document) => (document.toJSON() as { spec: { valuesTemplate: string } }).spec.valuesTemplate);
    assert.equal((parse(argoCd ?? "") as { dex: { enabled: boolean } }).dex.enabled, false);
    assert.deepEqual(Object.keys((parse(applications ?? "") as { applications: object }).applications), ["gateway"]);
    assert.equal(kept, "kept");
  });
});
