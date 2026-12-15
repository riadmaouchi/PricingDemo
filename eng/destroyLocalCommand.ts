import { join } from "node:path";
import { output, repositoryRoot, run, succeeds } from "./externalCommands.ts";

const kubeContext = process.env.KUBE_CONTEXT ?? output("kubectl", ["config", "current-context"]);
const environment = process.env.PRICING_ENVIRONMENT ?? "local";
const deploy = join(repositoryRoot, "deploy");
if (succeeds("helmfile", ["--version"])) {
  run("helmfile", ["--environment", environment, "--kube-context", kubeContext, "destroy"], { cwd: deploy });
} else {
  run("docker", ["run", "--rm", "-v", `${process.env.HOME}/.kube:/root/.kube:ro`, "-v", `${deploy}:/deploy`, "-w", "/deploy", "ghcr.io/helmfile/helmfile:v1.9.0", "helmfile", "--environment", environment, "--kube-context", kubeContext, "destroy"]);
}
run("kubectl", ["--context", kubeContext, "delete", "namespace", "pricing", "monitoring", "--ignore-not-found"]);
