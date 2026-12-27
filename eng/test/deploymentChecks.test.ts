import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  checkDatabaseMigrationsWaitForTheirDatabase,
  checkEveryNamespaceExists,
  checkEveryNamespacedResourceNamesItsNamespace,
  checkNetworkPoliciesSelectRealPods,
  checkNoEnvironmentVariableIsRepeated,
  checkPodsRespectPodSecurity,
  schemaLocationsIn,
  DeploymentFindings,
  deploymentProblems,
  installedReleases,
  type Manifest,
  manifestsOf,
  selectorMatches,
} from "../deploymentChecks.ts";

const deployment = (name: string, namespace: string, labels: Record<string, string>, podSpec?: Record<string, unknown>): Manifest => ({
  kind: "Deployment",
  metadata: { name, namespace },
  spec: { template: { metadata: { labels }, spec: podSpec ?? { containers: [{ name }] } } },
});
const networkPolicy = (target: Record<string, string>, sources: Record<string, string>[]): Manifest => ({
  kind: "NetworkPolicy",
  metadata: { name: "allow-to-pooler", namespace: "pricing" },
  spec: { podSelector: { matchLabels: target }, ingress: [{ from: sources.map((source) => ({ podSelector: { matchLabels: source } })) }] },
});
const pooler = (name: string): Manifest => ({ kind: "Pooler", apiVersion: "postgresql.cnpg.io/v1", metadata: { name, namespace: "pricing" }, spec: { cluster: { name: "instruments-db" } } });
const migration = (name: string, annotations: Record<string, string>): Manifest => ({ kind: "Job", metadata: { name, namespace: "pricing", annotations } });
const hostMount = { containers: [{ name: "agent" }], volumes: [{ name: "logs", hostPath: { path: "/var/log" } }] };
const problemsOf = (check: (findings: DeploymentFindings) => void) => {
  const findings = new DeploymentFindings("test");
  check(findings);
  return findings.problems;
};

describe("deployment checks", () => {
  it("reports a policy selecting the pooler by application name: it protects nothing", () => {
    const resources = [pooler("instruments-db-pooler-rw"), deployment("instruments-api", "pricing", { "app.kubernetes.io/name": "instruments-api" }), networkPolicy({ "app.kubernetes.io/name": "instruments-db-pooler" }, [{ "app.kubernetes.io/name": "instruments-api" }])];

    const problems = problemsOf((findings) => checkNetworkPoliciesSelectRealPods(resources, findings));

    assert.equal(problems.length, 1);
    assert.match(problems[0] ?? "", /protects no pod/);
  });

  it("accepts a policy selecting the pooler by its operator label, and a database instance by its cluster", () => {
    const cluster: Manifest = { kind: "Cluster", apiVersion: "postgresql.cnpg.io/v1", metadata: { name: "instruments-db", namespace: "pricing" }, spec: {} };
    const resources = [pooler("instruments-db-pooler-rw"), cluster, deployment("instruments-api", "pricing", { "app.kubernetes.io/name": "instruments-api" }), networkPolicy({ "cnpg.io/poolerName": "instruments-db-pooler-rw" }, [{ "app.kubernetes.io/name": "instruments-api" }]), networkPolicy({ "cnpg.io/cluster": "instruments-db", "cnpg.io/podRole": "instance" }, [])];

    assert.deepEqual(problemsOf((findings) => checkNetworkPoliciesSelectRealPods(resources, findings)), []);
  });

  it("reports a policy allowing a source that does not exist, but not one reaching another namespace", () => {
    const resources = [pooler("instruments-db-pooler-rw"), networkPolicy({ "cnpg.io/poolerName": "instruments-db-pooler-rw" }, [{ "app.kubernetes.io/name": "instrument-api" }])];
    const otherNamespace: Manifest = { kind: "NetworkPolicy", metadata: { name: "from-monitoring", namespace: "pricing" }, spec: { podSelector: {}, ingress: [{ from: [{ podSelector: { matchLabels: { app: "prometheus" } }, namespaceSelector: {} }] }] } };

    const problems = problemsOf((findings) => checkNetworkPoliciesSelectRealPods([...resources, otherNamespace], findings));

    assert.equal(problems.length, 1);
    assert.match(problems[0] ?? "", /source that does not exist/);
  });

  it("reports a variable written twice in a container, which a server-side apply refuses", () => {
    const address = { name: "services__market-news-api__http__0", value: "http://market-news-api:8080" };
    const once = deployment("gateway", "pricing", {}, { containers: [{ name: "gateway", env: [address] }], initContainers: [{ name: "wait", env: [address] }] });
    const twice = deployment("trader-agent-api", "pricing", {}, { containers: [{ name: "trader-agent-api", env: [address, { name: "TraderAgent__Enabled", value: "true" }, address] }] });

    const problems = deploymentProblems([once, twice], [], { environment: "test", deliveredByArgoCd: false, clusterPodSecurity: "privileged", namespacesCreatedOutside: [] });

    assert.deepEqual(problems, problemsOf((findings) => checkNoEnvironmentVariableIsRepeated([twice], findings)));
    assert.match(problems[0] ?? "", /trader-agent-api repeats services__market-news-api__http__0 on trader-agent-api/);
  });

  it("matches selector expressions as Kubernetes does", () => {
    const labels = { tier: "api", zone: "a" };
    assert.ok(selectorMatches({ matchExpressions: [{ key: "tier", operator: "In", values: ["api", "web"] }] }, labels));
    assert.ok(!selectorMatches({ matchExpressions: [{ key: "tier", operator: "NotIn", values: ["api"] }] }, labels));
    assert.ok(selectorMatches({ matchExpressions: [{ key: "zone", operator: "Exists" }, { key: "gpu", operator: "DoesNotExist" }] }, labels));
    assert.ok(!selectorMatches({ matchExpressions: [{ key: "gpu", operator: "In", values: ["yes"] }] }, labels));
    assert.ok(!selectorMatches({ matchLabels: { tier: "web" } }, labels));
  });

  it("reports a host path volume, host namespaces, a privileged container and a host port under baseline Pod Security", () => {
    const risky = deployment("node-agent", "monitoring", {}, { hostNetwork: true, containers: [{ name: "agent", securityContext: { privileged: true }, ports: [{ hostPort: 9100 }] }], volumes: [{ name: "logs", hostPath: { path: "/var/log" } }] });

    const problems = problemsOf((findings) => checkPodsRespectPodSecurity([risky], new Set(), "baseline", findings));

    assert.equal(problems.length, 1);
    for (const violation of ["hostNetwork", "hostPath volume logs", "privileged container agent", "hostPort 9100 on agent"]) {
      assert.match(problems[0] ?? "", new RegExp(violation));
    }
  });

  it("lets a privileged release, kube-system or a namespace labelled privileged mount the host", () => {
    const privilegedNamespace: Manifest = { kind: "Namespace", metadata: { name: "chaos-mesh", labels: { "pod-security.kubernetes.io/enforce": "privileged" } } };
    const agents = [deployment("node-agent", "monitoring", {}, hostMount), deployment("proxy", "kube-system", {}, hostMount), deployment("chaos", "chaos-mesh", {}, hostMount)];

    assert.deepEqual(problemsOf((findings) => checkPodsRespectPodSecurity([privilegedNamespace, ...agents], new Set(["monitoring"]), "baseline", findings)), []);
    assert.deepEqual(problemsOf((findings) => checkPodsRespectPodSecurity([deployment("node-agent", "anywhere", {}, hostMount)], new Set(), "privileged", findings)), []);
  });

  it("reports added capabilities beyond baseline only, in init containers and cron jobs too", () => {
    const proxy = deployment("ztunnel", "istio-system", {}, { containers: [{ name: "proxy", securityContext: { capabilities: { add: ["NET_ADMIN", "CHOWN"] } } }] });
    const cron: Manifest = { kind: "CronJob", metadata: { name: "backup", namespace: "pricing" }, spec: { jobTemplate: { spec: { template: { spec: { initContainers: [{ name: "init", securityContext: { capabilities: { add: ["SYS_ADMIN"] } } }] } } } } } };

    const problems = problemsOf((findings) => checkPodsRespectPodSecurity([proxy, cron], new Set(), "baseline", findings));

    assert.match(problems[0] ?? "", /NET_ADMIN/);
    assert.doesNotMatch(problems[0] ?? "", /CHOWN/);
    assert.match(problems[1] ?? "", /capabilities \["SYS_ADMIN"\] on init/);
  });

  it("reports a resource without namespace but ignores Helm tests and cluster-scoped kinds", () => {
    const resources: Manifest[] = [{ kind: "ConfigMap", metadata: { name: "nats-config" } }, { kind: "Pod", metadata: { name: "nats-test", annotations: { "helm.sh/hook": "test" } } }, { kind: "ClusterRole", metadata: { name: "reader" } }];

    const problems = problemsOf((findings) => checkEveryNamespacedResourceNamesItsNamespace(resources, findings));

    assert.equal(problems.length, 1);
    assert.match(problems[0] ?? "", /nats-config/);
  });

  it("reports a namespace nobody creates and accepts one created by its application", () => {
    const certgen = [deployment("certgen", "envoy-gateway-system", {})];

    assert.deepEqual(problemsOf((findings) => checkEveryNamespaceExists(certgen, new Set(["pricing"]), findings)), ["[test] namespace envoy-gateway-system is used by 1 resources but never created"]);
    assert.deepEqual(problemsOf((findings) => checkEveryNamespaceExists(certgen, new Set(["envoy-gateway-system"]), findings)), []);
  });

  it("runs database migrations in Argo CD wave 1 or as a Sync hook, never as a Helm hook", () => {
    const accepted = [migration("instruments-api-migrate-database", { "argocd.argoproj.io/hook": "Sync" }), migration("instruments-api-migrate-database-0a1b2c3d4e", { "argocd.argoproj.io/sync-wave": "1" })];
    const refused = [
      migration("instruments-api-migrate-database", { "helm.sh/hook": "pre-install,pre-upgrade" }),
      migration("instruments-api-migrate-database-0a1b2c3d4e", { "argocd.argoproj.io/sync-wave": "0" }),
      migration("instruments-api-migrate-database", { "argocd.argoproj.io/sync-wave": "1", "helm.sh/hook": "pre-upgrade" }),
    ];

    assert.deepEqual(problemsOf((findings) => checkDatabaseMigrationsWaitForTheirDatabase(accepted, findings)), []);
    assert.equal(problemsOf((findings) => checkDatabaseMigrationsWaitForTheirDatabase(refused, findings)).length, 3);
  });

  it("reads every manifest of a rendered file and runs the Argo CD checks only for an environment Argo CD delivers", () => {
    const resources = manifestsOf("---\nkind: ConfigMap\nmetadata:\n  name: loose\n---\n# empty\n---\n- not a manifest\n---\nkind: Secret\nmetadata:\n  name: kept\n  namespace: pricing\ndata:\n  key: =\n");
    const releases = installedReleases([{ name: "platform", namespace: "pricing", installed: true }, { name: "absent", namespace: "gone", installed: false }]);

    assert.deepEqual(resources.map((resource) => resource.metadata?.name), ["loose", "kept"]);
    assert.deepEqual(deploymentProblems(resources, releases, { environment: "local", deliveredByArgoCd: false, clusterPodSecurity: "privileged", namespacesCreatedOutside: [] }), []);
    assert.deepEqual(deploymentProblems(resources, releases, { environment: "staging", deliveredByArgoCd: true, clusterPodSecurity: "baseline", namespacesCreatedOutside: ["argocd"] }), [
      "[staging] ConfigMap -/loose has no namespace: a multi-namespace Argo CD application cannot place it",
    ]);
  });
});

describe("the schemas of the manifests", () => {
  it("are read from the directory fetched once when there is one", () => {
    const locations = schemaLocationsIn("/schemas").filter((argument) => argument !== "-schema-location");

    assert.equal(locations.length, 2);
    assert.ok(locations.every((location) => location.startsWith("/schemas/")));
  });

  it("are read where they are published on a workstation", () => {
    assert.deepEqual(schemaLocationsIn(undefined), [
      "-schema-location",
      "default",
      "-schema-location",
      "https://raw.githubusercontent.com/datreeio/CRDs-catalog/main/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json",
    ]);
  });
});
