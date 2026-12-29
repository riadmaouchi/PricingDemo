import { parseAllDocuments } from "yaml";
import { ordinal } from "./workspacePaths.ts";

export interface Metadata {
  name?: string;
  namespace?: string;
  labels?: Record<string, string>;
  annotations?: Record<string, string>;
}

export interface Manifest {
  kind: string;
  apiVersion?: string;
  metadata?: Metadata;
  spec?: Record<string, unknown>;
}

export interface Release {
  name: string;
  namespace: string;
  installed: boolean;
  labels?: string;
}

type Labels = Record<string, string>;
interface Selector {
  matchLabels?: Labels;
  matchExpressions?: { key: string; operator: string; values?: string[] }[];
}
interface Container {
  name?: string;
  env?: { name: string }[];
  securityContext?: { privileged?: boolean; capabilities?: { add?: string[] } };
  ports?: { hostPort?: number }[];
}
interface PodTemplate {
  metadata?: Metadata;
  spec?: {
    hostNetwork?: boolean;
    hostPID?: boolean;
    hostIPC?: boolean;
    volumes?: { name?: string; hostPath?: unknown }[];
    initContainers?: Container[];
    containers?: Container[];
  };
}

export const clusterScopedKinds = new Set([
  "Namespace", "CustomResourceDefinition", "ClusterRole", "ClusterRoleBinding", "StorageClass", "PriorityClass", "MutatingWebhookConfiguration",
  "ValidatingWebhookConfiguration", "APIService", "IngressClass", "RuntimeClass", "CSIDriver", "PersistentVolume", "GatewayClass", "ClusterIssuer",
  "ClusterPolicy", "ValidatingAdmissionPolicy", "ValidatingAdmissionPolicyBinding", "MutatingAdmissionPolicy", "MutatingAdmissionPolicyBinding",
  "ClusterImagePolicy", "ClusterSecretStore", "Project",
]);
const namespacesExistingBeforeAnySync = new Set(["default", "kube-system", "kube-public", "kube-node-lease"]);
const namespacesExemptFromPodSecurity = new Set(["kube-system"]);
export const podSecurityLevels = ["restricted", "baseline", "privileged"];
const baselineAllowedCapabilities = new Set(["AUDIT_WRITE", "CHOWN", "DAC_OVERRIDE", "FOWNER", "FSETID", "KILL", "MKNOD", "NET_BIND_SERVICE", "SETFCAP", "SETGID", "SETPCAP", "SETUID", "SYS_CHROOT"]);
const workloadKinds = new Set(["Deployment", "StatefulSet", "DaemonSet", "ReplicaSet", "Job", "CronJob", "Pod"]);

const field = <T>(value: unknown): T | undefined => (value ?? undefined) as T | undefined;

export function manifestsOf(yamlText: string): Manifest[] {
  return parseAllDocuments(yamlText, { logLevel: "silent" })
    .map((document) => document.toJSON() as unknown)
    .filter((document): document is Manifest => document !== null && typeof document === "object" && !Array.isArray(document) && "kind" in document);
}

export class DeploymentFindings {
  readonly problems: string[] = [];
  private readonly environment: string;

  constructor(environment: string) {
    this.environment = environment;
  }

  report(problem: string): void {
    this.problems.push(`[${this.environment}] ${problem}`);
  }
}

export const describe = (resource: Manifest) => `${resource.kind} ${resource.metadata?.namespace ?? "-"}/${resource.metadata?.name ?? "?"}`;
const namespaceOf = (resource: Manifest) => resource.metadata?.namespace;
const annotationsOf = (resource: Manifest) => resource.metadata?.annotations ?? {};
const isHelmTest = (resource: Manifest) => (annotationsOf(resource)["helm.sh/hook"] ?? "").includes("test");

export function podTemplateOf(resource: Manifest): PodTemplate | undefined {
  const spec = resource.spec ?? {};
  if (resource.kind === "Pod") {
    return { metadata: resource.metadata ?? {}, spec } as PodTemplate;
  }
  if (resource.kind === "CronJob") {
    return field<{ spec?: { template?: PodTemplate } }>(spec.jobTemplate)?.spec?.template;
  }
  return workloadKinds.has(resource.kind) ? field<PodTemplate>(spec.template) : undefined;
}

function renderedNamespaces(resources: readonly Manifest[]): Map<string, Manifest> {
  return new Map(resources.filter((resource) => resource.kind === "Namespace").map((resource) => [resource.metadata?.name ?? "", resource]));
}

export function checkEveryNamespacedResourceNamesItsNamespace(resources: readonly Manifest[], findings: DeploymentFindings): void {
  for (const resource of resources) {
    if (!clusterScopedKinds.has(resource.kind) && !isHelmTest(resource) && !namespaceOf(resource)) {
      findings.report(`${describe(resource)} has no namespace: a multi-namespace Argo CD application cannot place it`);
    }
  }
}

export function checkEveryNamespaceExists(resources: readonly Manifest[], namespacesCreatedByApplications: ReadonlySet<string>, findings: DeploymentFindings): void {
  const available = new Set([...renderedNamespaces(resources).keys(), ...namespacesExistingBeforeAnySync, ...namespacesCreatedByApplications]);
  const missing = new Map<string, number>();
  for (const resource of resources) {
    const namespace = namespaceOf(resource);
    if (namespace && !available.has(namespace)) {
      missing.set(namespace, (missing.get(namespace) ?? 0) + 1);
    }
  }
  for (const [namespace, count] of [...missing].sort(([left], [right]) => ordinal(left, right))) {
    findings.report(`namespace ${namespace} is used by ${count} resources but never created`);
  }
}

function containerViolations(container: Container): string[] {
  const security = container.securityContext ?? {};
  const added = (security.capabilities?.add ?? []).filter((capability) => !baselineAllowedCapabilities.has(capability)).sort(ordinal);
  return [
    ...(security.privileged ? [`privileged container ${container.name}`] : []),
    ...(added.length > 0 ? [`capabilities ${JSON.stringify(added)} on ${container.name}`] : []),
    ...(container.ports ?? []).filter((port) => port.hostPort).map((port) => `hostPort ${port.hostPort} on ${container.name}`),
  ];
}

export function podSecurityViolations(template: PodTemplate): string[] {
  const spec = template.spec ?? {};
  return [
    ...(["hostNetwork", "hostPID", "hostIPC"] as const).filter((hostNamespace) => spec[hostNamespace]),
    ...(spec.volumes ?? []).filter((volume) => "hostPath" in volume).map((volume) => `hostPath volume ${volume.name}`),
    ...[...(spec.initContainers ?? []), ...(spec.containers ?? [])].flatMap(containerViolations),
  ];
}

export function enforcedPodSecurity(namespace: string, namespaces: ReadonlyMap<string, Manifest>, privilegedNamespaces: ReadonlySet<string>, clusterDefault: string): string {
  if (namespacesExemptFromPodSecurity.has(namespace) || privilegedNamespaces.has(namespace)) {
    return "privileged";
  }
  return namespaces.get(namespace)?.metadata?.labels?.["pod-security.kubernetes.io/enforce"] ?? clusterDefault;
}

export function checkPodsRespectPodSecurity(resources: readonly Manifest[], privilegedNamespaces: ReadonlySet<string>, clusterDefault: string, findings: DeploymentFindings): void {
  const namespaces = renderedNamespaces(resources);
  for (const resource of resources) {
    const template = podTemplateOf(resource);
    const namespace = namespaceOf(resource);
    if (!template || !namespace || enforcedPodSecurity(namespace, namespaces, privilegedNamespaces, clusterDefault) === "privileged") {
      continue;
    }
    const violations = podSecurityViolations(template);
    if (violations.length > 0) {
      findings.report(`${describe(resource)} violates Pod Security baseline enforced on ${namespace}: ${violations.join(", ")}`);
    }
  }
}

export function checkNoEnvironmentVariableIsRepeated(resources: readonly Manifest[], findings: DeploymentFindings): void {
  for (const resource of resources) {
    const spec = podTemplateOf(resource)?.spec;
    for (const container of [...(spec?.initContainers ?? []), ...(spec?.containers ?? [])]) {
      const names = (container.env ?? []).map((variable) => variable.name);
      const repeated = [...new Set(names.filter((name, position) => names.indexOf(name) !== position))];
      if (repeated.length > 0) {
        findings.report(`${describe(resource)} repeats ${repeated.join(", ")} on ${container.name}: a server-side apply refuses it and the release is rolled back`);
      }
    }
  }
}

function operatorManagedPodLabels(resource: Manifest): Labels[] {
  const name = resource.metadata?.name ?? "";
  const spec = resource.spec ?? {};
  const inherited = field<{ labels?: Labels }>(spec.inheritedMetadata)?.labels ?? {};
  if (resource.kind === "Cluster" && (resource.apiVersion ?? "").startsWith("postgresql.cnpg.io")) {
    return [{ ...inherited, "cnpg.io/cluster": name, "cnpg.io/podRole": "instance", "app.kubernetes.io/name": "postgresql" }];
  }
  if (resource.kind === "Pooler") {
    const templateLabels = field<PodTemplate>(spec.template)?.metadata?.labels ?? {};
    const cluster = field<{ name?: string }>(spec.cluster)?.name ?? "";
    return [{ ...templateLabels, "cnpg.io/poolerName": name, "cnpg.io/podRole": "pooler", "cnpg.io/cluster": cluster, "app.kubernetes.io/name": "postgresql" }];
  }
  return [];
}

function podLabelsByNamespace(resources: readonly Manifest[]): Map<string, Labels[]> {
  const labels = new Map<string, Labels[]>();
  for (const resource of resources) {
    const namespace = namespaceOf(resource);
    if (!namespace) {
      continue;
    }
    const template = podTemplateOf(resource);
    const found = [...(template ? [template.metadata?.labels ?? {}] : []), ...operatorManagedPodLabels(resource)];
    labels.set(namespace, [...(labels.get(namespace) ?? []), ...found]);
  }
  return labels;
}

export function selectorMatches(selector: Selector, labels: Labels): boolean {
  if (Object.entries(selector.matchLabels ?? {}).some(([key, value]) => labels[key] !== value)) {
    return false;
  }
  return (selector.matchExpressions ?? []).every(({ key, operator, values = [] }) => {
    switch (operator) {
      case "In":
        return values.includes(labels[key] ?? "\u0000");
      case "NotIn":
        return !values.includes(labels[key] ?? "\u0000");
      case "Exists":
        return key in labels;
      case "DoesNotExist":
        return !(key in labels);
      default:
        return true;
    }
  });
}

const isEmpty = (selector: Selector | undefined) => selector === undefined || Object.keys(selector).length === 0;

export function checkNetworkPoliciesSelectRealPods(resources: readonly Manifest[], findings: DeploymentFindings): void {
  const pods = podLabelsByNamespace(resources);
  for (const policy of resources.filter((resource) => resource.kind === "NetworkPolicy")) {
    const namespace = namespaceOf(policy) ?? "";
    const candidates = pods.get(namespace) ?? [];
    const spec = policy.spec ?? {};
    const target = field<Selector>(spec.podSelector);
    if (!isEmpty(target) && !candidates.some((labels) => selectorMatches(target as Selector, labels))) {
      findings.report(`${describe(policy)} protects no pod: podSelector ${JSON.stringify(target)} matches nothing in ${namespace}`);
    }
    for (const rule of field<{ from?: { podSelector?: Selector; namespaceSelector?: Selector }[] }[]>(spec.ingress) ?? []) {
      for (const peer of rule.from ?? []) {
        const source = peer.podSelector;
        if (!isEmpty(source) && !("namespaceSelector" in peer) && !candidates.some((labels) => selectorMatches(source as Selector, labels))) {
          findings.report(`${describe(policy)} allows a source that does not exist: podSelector ${JSON.stringify(source)} matches nothing in ${namespace}`);
        }
      }
    }
  }
}

export function checkDatabaseMigrationsWaitForTheirDatabase(resources: readonly Manifest[], findings: DeploymentFindings): void {
  for (const resource of resources) {
    if (resource.kind === "Job" && (resource.metadata?.name ?? "").includes("migrate-database")) {
      const annotations = annotationsOf(resource);
      const runsAfterDatabases = annotations["argocd.argoproj.io/hook"] === "Sync" || Number.parseInt(annotations["argocd.argoproj.io/sync-wave"] ?? "0", 10) >= 1;
      if (!runsAfterDatabases || "helm.sh/hook" in annotations) {
        findings.report(`${describe(resource)} must run in Argo CD wave 1 or later, without Helm hook, so it runs after its database exists`);
      }
    }
  }
}

export const installedReleases = (releases: readonly Release[]) => releases.filter((release) => release.installed);

export const privilegedNamespacesOf = (releases: readonly Release[]) => new Set(releases.filter((release) => (release.labels ?? "").includes("podSecurity:privileged")).map((release) => release.namespace));

export interface CheckOptions {
  environment: string;
  deliveredByArgoCd: boolean;
  clusterPodSecurity: string;
  namespacesCreatedOutside: readonly string[];
}

export function deploymentProblems(resources: readonly Manifest[], releases: readonly Release[], options: CheckOptions): string[] {
  const findings = new DeploymentFindings(options.environment);
  checkPodsRespectPodSecurity(resources, privilegedNamespacesOf(releases), options.clusterPodSecurity, findings);
  checkNetworkPoliciesSelectRealPods(resources, findings);
  checkNoEnvironmentVariableIsRepeated(resources, findings);
  if (options.deliveredByArgoCd) {
    checkEveryNamespacedResourceNamesItsNamespace(resources, findings);
    checkEveryNamespaceExists(resources, new Set([...releases.map((release) => release.namespace), ...options.namespacesCreatedOutside]), findings);
    checkDatabaseMigrationsWaitForTheirDatabase(resources, findings);
  }
  return findings.problems;
}

const publishedCustomResourceSchemas = "https://raw.githubusercontent.com/datreeio/CRDs-catalog/main";

export function schemaLocationsIn(directory: string | undefined): string[] {
  const kubernetes = directory ? `${directory}/kubernetes/{{.NormalizedKubernetesVersion}}-standalone{{.StrictSuffix}}/{{.ResourceKind}}{{.KindSuffix}}.json` : "default";
  const customResources = directory ? `${directory}/custom-resources` : publishedCustomResourceSchemas;
  return ["-schema-location", kubernetes, "-schema-location", `${customResources}/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json`];
}
