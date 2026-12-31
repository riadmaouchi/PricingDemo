import { mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { arch, tmpdir } from "node:os";
import { join } from "node:path";
import { dotnetImages } from "./imageFingerprints.ts";
import { announce, output, outputOrNothing, repositoryRoot, run, succeeds } from "./externalCommands.ts";
import { runtimeIdentifierOf } from "./workstationDelivery.ts";

const kubeContext = process.env.KUBE_CONTEXT ?? output("kubectl", ["config", "current-context"]);
const environment = process.env.PRICING_ENVIRONMENT ?? "local";
const imageTag = "local";
const imageRegistry = process.env.IMAGE_REGISTRY ?? "";
const clusterImageRegistry = process.env.CLUSTER_IMAGE_REGISTRY ?? "pricing";
const helmfileImage = "ghcr.io/helmfile/helmfile:v1.9.0";
const runtimeIdentifier = runtimeIdentifierOf(arch());
const deploy = join(repositoryRoot, "deploy");
const secretValue = (namespace: string, secret: string, key: string) => {
  const encoded = outputOrNothing("kubectl", ["--context", kubeContext, "-n", namespace, "get", "secret", secret, "-o", `jsonpath={.data.${key}}`]);
  return encoded ? Buffer.from(encoded, "base64").toString("utf8") : "";
};

announce(`Target Kubernetes context: ${kubeContext} (environment ${environment})`);
output("kubectl", ["--context", kubeContext, "cluster-info"]);

announce("Building service images with the .NET SDK container support");
for (const { project, repository } of dotnetImages) {
  run("dotnet", ["publish", join(repositoryRoot, project), "--configuration", "Release", "-r", runtimeIdentifier, "--self-contained", "false", "-t:PublishContainer", `-p:ContainerRegistry=${imageRegistry}`, `-p:ContainerRepository=pricing/${repository}`, `-p:ContainerImageTag=${imageTag}`, "-v", "quiet"]);
}
for (const [image, context, description] of [["web", "web", "the desk UI image"], ["keycloak", "deploy/keycloak", "the optimized Keycloak image"], ["postgres-market-history", "deploy/postgres-market-history", "the TimescaleDB image of the market history"]] as const) {
  announce(`Building ${description}`);
  run("docker", ["build", "--quiet", "-t", `pricing/${image}:${imageTag}`, join(repositoryRoot, context)]);
  if (imageRegistry) {
    run("docker", ["tag", `pricing/${image}:${imageTag}`, `${imageRegistry}/pricing/${image}:${imageTag}`]);
    run("docker", ["push", "--quiet", `${imageRegistry}/pricing/${image}:${imageTag}`]);
  }
}
if (kubeContext.startsWith("kind-")) {
  announce("Loading images into the kind cluster");
  for (const repository of [...dotnetImages.map((image) => image.repository), "web", "keycloak", "postgres-market-history"]) {
    run("kind", ["load", "docker-image", `pricing/${repository}:${imageTag}`, "--name", kubeContext.slice("kind-".length)]);
  }
}

announce("Deploying operators, observability, identity and the pricing platform");
const helmfileArguments = ["--environment", environment, "--kube-context", kubeContext, "--state-values-set", `imageRegistry=${clusterImageRegistry}`, "--state-values-set", `imagePullPolicy=${process.env.IMAGE_PULL_POLICY ?? "Never"}`, "apply", "--skip-diff-on-install"];
if (succeeds("helmfile", ["--version"])) {
  run("helmfile", helmfileArguments, { cwd: deploy });
} else {
  const kubeconfig = join(mkdtempSync(join(tmpdir(), "deploy-local-")), "config");
  writeFileSync(kubeconfig, output("kubectl", ["config", "view", "--minify", "--flatten", "--context", kubeContext]));
  const server = output("kubectl", ["config", "view", "--minify", "--context", kubeContext, "-o", "jsonpath={.clusters[0].cluster.server}"]);
  const serverHost = new URL(server).hostname;
  if (["127.0.0.1", "localhost", "0.0.0.0"].includes(serverHost)) {
    const clusterName = output("kubectl", ["config", "view", "--minify", "--context", kubeContext, "-o", "jsonpath={.clusters[0].name}"]);
    writeFileSync(kubeconfig, readFileSync(kubeconfig, "utf8").replaceAll(`https://${serverHost}`, "https://host.docker.internal"));
    output("kubectl", ["config", "set-cluster", clusterName, `--tls-server-name=${serverHost === "0.0.0.0" ? "host.docker.internal" : serverHost}`], { env: { KUBECONFIG: kubeconfig } });
  }
  run("docker", ["run", "--rm", "-v", `${kubeconfig}:/root/.kube/config:ro`, "-v", `${deploy}:/deploy`, "-w", "/deploy", helmfileImage, "helmfile", ...helmfileArguments]);
}

const publicHost = /^publicHost:\s*(\S+)/m.exec(readFileSync(join(deploy, "environments", `${environment}.yaml`), "utf8"))?.[1] ?? "";
announce("Pricing platform is up");
console.log(
  [
    `  Desk UI          https://${publicHost}`,
    `  Client site      https://client.${publicHost}/client.html`,
    `  Identity         https://identity.${publicHost}/admin   (platform-admin / ${secretValue("pricing", "pricing-platform-oidc-clients", "keycloak-admin")})`,
    `  Grafana          https://grafana.${publicHost}          (admin / ${secretValue("monitoring", "grafana-admin", "admin-password") || secretValue("monitoring", "kube-prometheus-stack-grafana", "admin-password") || "not generated yet"})`,
    "  Trader account   trader / trader (password change required at first sign-in)",
    "  Client account   client / client (password change required at first sign-in)",
  ].join("\n"),
);
