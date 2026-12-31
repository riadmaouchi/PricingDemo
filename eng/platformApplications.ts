import { parse, parseAllDocuments, stringify } from "yaml";

export interface HelmfileRelease {
  name: string;
  namespace: string;
  installed: boolean;
  labels?: string;
}

type Values = Record<string, unknown>;

export function labelsOf(release: HelmfileRelease): Record<string, string> {
  return Object.fromEntries(
    (release.labels ?? "")
      .split(",")
      .filter((pair) => pair.includes(":"))
      .map((pair) => [pair.slice(0, pair.indexOf(":")), pair.slice(pair.indexOf(":") + 1)]),
  );
}

export function applicationFor(release: HelmfileRelease, repository: string, revision: string) {
  const syncPolicy: Values = {
    automated: { prune: true, selfHeal: true },
    retry: { limit: 30, refresh: true, backoff: { duration: "15s", factor: 2, maxDuration: "3m" } },
    syncOptions: ["ServerSideApply=true", "ApplyOutOfSyncOnly=true", "SkipDryRunOnMissingResource=true", "CreateNamespace=true"],
  };
  if (labelsOf(release).podSecurity === "privileged") {
    syncPolicy.managedNamespaceMetadata = { labels: { "pod-security.kubernetes.io/enforce": "privileged" } };
  }
  return {
    namespace: "argocd",
    finalizers: ["resources-finalizer.argocd.argoproj.io/foreground"],
    project: "pricing-platform",
    source: { repoURL: repository, targetRevision: revision, path: release.name, directory: { recurse: true } },
    destination: { server: "https://kubernetes.default.svc", namespace: release.namespace },
    syncPolicy,
  };
}

export function platformApplicationsValues(releases: readonly HelmfileRelease[], repository: string, revision: string) {
  return {
    projects: {
      "pricing-platform": {
        namespace: "argocd",
        description: "Option pricing platform and its operators",
        sourceRepos: [repository],
        destinations: [{ server: "https://kubernetes.default.svc", namespace: "*" }],
        clusterResourceWhitelist: [{ group: "*", kind: "*" }],
      },
    },
    applications: Object.fromEntries(releases.filter((release) => release.installed).map((release) => [release.name, applicationFor(release, repository, revision)])),
  };
}

const isValues = (value: unknown): value is Values => value !== null && typeof value === "object" && !Array.isArray(value);

export function mergedInto(target: Values, overrides: Values): Values {
  const merged = Object.entries(overrides).map(([key, value]) => {
    const current = Object.hasOwn(target, key) ? target[key] : undefined;
    return [key, isValues(value) && isValues(current) ? mergedInto(current, value) : value] as const;
  });
  return { ...target, ...Object.fromEntries(merged) };
}

export function workstationArgoCdValues(argoCdValues: Values, workstationOverrides: Values, deploymentRepository: string): Values {
  const values = structuredClone(mergedInto(argoCdValues, workstationOverrides));
  const configs = (values.configs ?? {}) as Values;
  values.configs = configs;
  configs.params = { ...((configs.params ?? {}) as Values), "controller.repo.server.timeout.seconds": "600" };
  configs.cm = { ...((configs.cm ?? {}) as Values), "timeout.reconciliation": "600s" };
  configs.repositories = { "pricing-platform-deployment": { url: deploymentRepository, type: "oci", name: "pricing-platform-deployment", insecureOCIForceHttp: "true" } };
  delete configs.cmp;
  const repoServer = (values.repoServer ?? {}) as Values;
  delete repoServer.extraContainers;
  delete repoServer.volumes;
  return values;
}

export interface ContinuousDeliveryInputs {
  manifestsYaml: string;
  argoCdValuesYaml: string;
  workstationOverridesYaml: string;
  releases: readonly HelmfileRelease[];
  deploymentRepository: string;
  revision: string;
}

export function continuousDeliveryManifests(inputs: ContinuousDeliveryInputs): string {
  const argoCdValues = stringify(workstationArgoCdValues(parse(inputs.argoCdValuesYaml) as Values, parse(inputs.workstationOverridesYaml) as Values, inputs.deploymentRepository));
  const applications = stringify(platformApplicationsValues(inputs.releases, inputs.deploymentRepository, inputs.revision));
  return parseAllDocuments(inputs.manifestsYaml)
    .map((document) => {
      const manifest = document.toJSON() as { spec: { valuesTemplate: string } };
      if (manifest.spec.valuesTemplate === "ARGO_CD_VALUES") {
        manifest.spec.valuesTemplate = argoCdValues;
      } else if (manifest.spec.valuesTemplate === "PLATFORM_APPLICATIONS") {
        manifest.spec.valuesTemplate = applications;
      }
      return stringify(manifest);
    })
    .join("---\n");
}
