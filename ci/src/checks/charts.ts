import { type Container, dag, type Directory } from "@dagger.io/dagger";
import { helmImage } from "./checkTools.js";

export function chartWithDependencies(chart: Directory): Container {
  return dag
    .container()
    .from(helmImage)
    .withExec(["helm", "repo", "add", "nats", "https://nats-io.github.io/k8s/helm/charts/"])
    .withExec(["helm", "repo", "add", "redpanda", "https://charts.redpanda.com"])
    .withDirectory("/chart", chart)
    .withWorkdir("/chart")
    .withExec(["helm", "dependency", "build"]);
}
