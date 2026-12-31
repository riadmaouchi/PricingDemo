export const deploymentEnvironments: Readonly<Record<string, string>> = { local: "local", workstation: "workstation", staging: "staging", sandbox: "sandbox", production: "production" };

export function deploymentEnvironmentNamed(name: string): string {
  const environment = deploymentEnvironments[name];
  if (environment === undefined) {
    throw new Error(`unknown environment ${name}: ${Object.keys(deploymentEnvironments).join(", ")}`);
  }
  return environment;
}

const installedByHelmfile: ReadonlySet<string> = new Set(["local", "sandbox"]);

export const isDeliveredByArgoCd = (environment: string) => !installedByHelmfile.has(environment);

export interface RenderChoices {
  environment: string;
  imageTag?: string | undefined;
  imageTagsFile?: string | undefined;
  monitoringOn: boolean;
  profilingOn: boolean;
  assistantOn: boolean;
}

export const renderedApiVersions = ["monitoring.coreos.com/v1", "gateway.networking.k8s.io/v1", "postgresql.cnpg.io/v1", "external-secrets.io/v1"];

export function stateValueArguments(choices: RenderChoices): string[] {
  const onWorkstation = choices.environment === "workstation";
  return [
    ...(choices.imageTag ? ["--state-values-set", `imageTag=${choices.imageTag}`] : []),
    ...(choices.imageTagsFile ? ["--state-values-file", choices.imageTagsFile] : []),
    ...(onWorkstation && choices.monitoringOn ? ["--state-values-set", "components.monitoring=true"] : []),
    ...(onWorkstation && choices.profilingOn ? ["--state-values-set", "components.profiling=true"] : []),
    ...(onWorkstation && choices.assistantOn ? ["--state-values-set", "simulatedAssistant=true"] : []),
  ];
}

export function releaseListArguments(choices: RenderChoices): string[] {
  return ["--environment", choices.environment, ...stateValueArguments(choices), "list", "--output", "json"];
}

export function templateArguments(choices: RenderChoices, outputDirectory: string): string[] {
  return [
    "--environment", choices.environment, ...stateValueArguments(choices), "--quiet", "template", "--include-crds",
    "--output-dir", outputDirectory, "--output-dir-template", "{{ .OutputDir }}/{{ .Release.Name }}",
    "--args", renderedApiVersions.map((apiVersion) => `--api-versions ${apiVersion}`).join(" "),
  ];
}

export function withCertificatesIssuedByCertManager(manifest: string): string {
  return manifest
    .split("\n")
    .map((line) => {
      const indentation = line.length - line.trimStart().length;
      return line.trimStart().startsWith("rollme: ") ? `${line.slice(0, indentation)}rollme: "certificates-issued-by-cert-manager"` : line;
    })
    .join("\n");
}

export function differingFiles(first: ReadonlyMap<string, string>, second: ReadonlyMap<string, string>): string[] {
  const paths = new Set([...first.keys(), ...second.keys()]);
  return [...paths].filter((path) => first.get(path) !== second.get(path)).sort((left, right) => left.localeCompare(right));
}
