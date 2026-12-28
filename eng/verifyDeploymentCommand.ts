import { execFileSync } from "node:child_process";
import { mkdtempSync, readdirSync, readFileSync, rmSync, statSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { deploymentProblems, installedReleases, manifestsOf, schemaLocationsIn, type Release } from "./deploymentChecks.ts";
import { deploymentEnvironmentNamed, deploymentEnvironments, differingFiles, isDeliveredByArgoCd } from "./deploymentRender.ts";
import { renderDeployment } from "./renderDeploymentCommand.ts";
import { installedTool } from "./installedTools.ts";

const kubernetesVersion = "1.37.0";
const environments = process.argv.length > 2 ? process.argv.slice(2).map(deploymentEnvironmentNamed) : Object.values(deploymentEnvironments);
const announce = (step: string) => console.log(`\n\u001b[1;34m▶ ${step}\u001b[0m`);
const filesOf = (directory: string) =>
  new Map(
    readdirSync(directory, { recursive: true, encoding: "utf8" })
      .filter((path) => statSync(join(directory, path)).isFile())
      .map((path) => [path, readFileSync(join(directory, path), "utf8")]),
  );

let failures = 0;
for (const environment of environments) {
  announce(`Rendering ${environment}, one directory per release`);
  const rendered = renderDeployment(environment);

  announce(`${environment} renders the same manifests twice (no value generated at render time)`);
  const secondRender = renderDeployment(environment, mkdtempSync(join(tmpdir(), `${environment}-`)));
  const differences = differingFiles(filesOf(rendered), filesOf(secondRender));
  rmSync(secondRender, { recursive: true, force: true });
  if (differences.length > 0) {
    console.error(`${environment}: two renders differ (${differences.join(", ")}); generate secrets in the cluster (External Secrets), never at render time`);
    failures++;
  }

  announce(`Schemas of ${environment} (kubeconform, Kubernetes ${kubernetesVersion})`);
  try {
    execFileSync(installedTool("kubeconform"), ["-strict", "-summary", "-ignore-missing-schemas", "-ignore-filename-pattern", "releases[.]json", "-kubernetes-version", kubernetesVersion, ...schemaLocationsIn(process.env.KUBERNETES_SCHEMAS), rendered], { stdio: "inherit" });
  } catch {
    failures++;
  }

  announce(`Namespaces, Pod Security, network policies and ordering of ${environment}`);
  const files = filesOf(rendered);
  const resources = [...files].filter(([path]) => path.endsWith(".yaml")).flatMap(([, text]) => manifestsOf(text));
  const releases = installedReleases(JSON.parse(files.get("releases.json") ?? "[]") as Release[]);
  const byArgoCd = isDeliveredByArgoCd(environment);
  const problems = deploymentProblems(resources, releases, { environment, deliveredByArgoCd: byArgoCd, clusterPodSecurity: environment === "local" ? "privileged" : "baseline", namespacesCreatedOutside: byArgoCd ? ["argocd"] : [] });
  for (const problem of problems) {
    console.log(problem);
  }
  console.log(`[${environment}] ${resources.length} resources checked, ${problems.length} problems`);
  failures += problems.length > 0 ? 1 : 0;
}

if (failures > 0) {
  console.error(`${failures} deployment check(s) failed`);
  process.exitCode = 1;
}
