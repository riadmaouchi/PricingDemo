import { type Container, dag, type Directory, type File, ReturnType } from "@dagger.io/dagger";
import { chartWithDependencies } from "./charts.js";
import { helmfileImage, helmImage, trivyImage } from "./checkTools.js";
import { nodeImage } from "./imageVersions.js";
import { chartKubernetesVersion, fetchedSchemas, schemaLocations, schemasPath } from "./kubernetesSchemas.js";
import type { Pipeline } from "./pipeline.js";
import { engWithDependencies } from "./pipelineTools.js";
import { scannedWithFindings } from "./scanners.js";

const kubeconformImage = "ghcr.io/yannh/kubeconform:v0.8.0";
const prometheusImage = "prom/prometheus:v3.17.0@sha256:a6f2ddb4d32d78318cb4b13444db5bc15121785be19b74599ae1067a9a20761c";
const slothImage = "ghcr.io/slok/sloth:v0.16.0@sha256:f0f0075b0d45c1cf684e92947508cc1d5bf573925f785f803a439b2306c8b9a5";
const managedDatabaseImage = "postgres:19-alpine@sha256:6b82e2d3451fb17269ec8993e3aaad8e02f8d729c8c207a0a3cb83a3e938b6b8";
const helmUnitTestImage = "helmunittest/helm-unittest:4.3.2-1.3.0";
const neverReleasedVersion = "99.0.0";

export function helmLint(pipeline: Pipeline): Promise<string> {
  const chart = pipeline.source.directory("deploy/helm/pricing-platform");
  const helm = chartWithDependencies(chart).withExec(["helm", "lint", "--strict", "."]);
  const renderings = [
    ["helm", "template", "pricing", ".", "--output-dir", "/rendered/nats"],
    ["helm", "template", "pricing", ".", "--set", "messaging.transport=Redpanda", "--set", "brokers.nats=false", "--set", "brokers.redpanda=true", "--output-dir", "/rendered/redpanda"],
    ["helm", "template", "pricing", ".", "--set", "messaging.transport=RabbitMq", "--set", "messaging.rabbitMq.connectionStringSecret=rabbitmq", "--set", "brokers.nats=false", "--set", "autoscalingEngine=Keda", "--output-dir", "/rendered/rabbitmq"],
    ["helm", "template", "pricing", ".", "--set", "messaging.transport=Dapr", "--set", "brokers.nats=false", "--set", "brokers.redpanda=true", "--set", "supplyChain.requireSignedImages=true", "--output-dir", "/rendered/dapr"],
  ];
  const rendered = renderings.reduce((container, command) => container.withExec(command), helm).directory("/rendered");
  return dag
    .container()
    .from(kubeconformImage)
    .withMountedDirectory(schemasPath, fetchedSchemas())
    .withDirectory("/rendered", rendered)
    .withExec(["/kubeconform", "-strict", "-summary", "-ignore-missing-schemas", "-kubernetes-version", chartKubernetesVersion, ...schemaLocations, "/rendered"])
    .stdout();
}

export function deploymentChecks(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(helmfileImage)
    .withFile("/usr/local/bin/kubeconform", dag.container().from(kubeconformImage).file("/kubeconform"))
    .withExec(["apk", "add", "--no-cache", "libstdc++", "libatomic"])
    .withFile("/usr/local/bin/node", dag.container().from(nodeImage).file("/usr/local/bin/node"))
    .withMountedCache("/var/cache/deployment-checks", dag.cacheVolume("deployment-checks"))
    .withEnvVariable("XDG_CACHE_HOME", "/var/cache/deployment-checks")
    .withEnvVariable("HELM_CACHE_HOME", "/var/cache/deployment-checks/helm")
    .withEnvVariable("HELMFILE_CACHE_HOME", "/var/cache/deployment-checks/helmfile")
    .withDirectory("/workspace/deploy", pipeline.source.directory("deploy"))
    .withDirectory("/workspace/eng", engWithDependencies(pipeline))
    .withMountedDirectory(schemasPath, fetchedSchemas())
    .withEnvVariable("KUBERNETES_SCHEMAS", schemasPath)
    .withWorkdir("/workspace")
    .withExec(["node", "eng/verifyDeploymentCommand.ts"])
    .stdout();
}

const alertRules = ["service-objectives", "model-against-the-market", "books-of-the-desk", "books-of-the-token"];

function rulesOfTheObjectives(pipeline: Pipeline): File {
  return dag
    .container()
    .from(slothImage)
    .withUser("root")
    .withFile("/objectives.yaml", pipeline.source.file("deploy/observability/service-objectives.yaml"))
    .withExec(["generate", "--input", "/objectives.yaml", "--out", "/rules.yaml"], { useEntrypoint: true })
    .file("/rules.yaml");
}

export function serviceObjectiveRules(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(prometheusImage)
    .withDirectory("/deploy/helm/pricing-platform/files/alerts", pipeline.source.directory("deploy/helm/pricing-platform/files/alerts"))
    .withDirectory("/deploy/observability/tests", pipeline.source.directory("deploy/observability/tests"))
    .withWorkdir("/deploy/observability/tests")
    .withEntrypoint([])
    .withFile("/generated/service-objectives.yaml", rulesOfTheObjectives(pipeline))
    .withExec(["diff", "/deploy/helm/pricing-platform/files/alerts/service-objectives.yaml", "/generated/service-objectives.yaml"])
    .withExec(["promtool", "check", "rules", ...alertRules.map((rules) => `/deploy/helm/pricing-platform/files/alerts/${rules}.yaml`)])
    .withExec(["promtool", "test", "rules", ...alertRules.map((rules) => `${rules}_test.yaml`)])
    .stdout();
}

export async function helmUnitTests(pipeline: Pipeline): Promise<string> {
  return (await Promise.all([platformChartUnitTests(pipeline), chartUnitTests(pipeline.source.directory("deploy/helm/cluster-baseline"))])).join("\n");
}

function chartUnitTests(chart: Directory): Promise<string> {
  return dag
    .container()
    .from(helmUnitTestImage)
    .withDirectory("/apps", chart, { owner: "1000:1000" })
    .withWorkdir("/apps")
    .withExec(["helm", "unittest", "--strict", "-f", "tests/*_test.yaml", "."])
    .stdout();
}

function platformChartUnitTests(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(helmUnitTestImage)
    .withDirectory("/apps", chartWithDependencies(pipeline.source.directory("deploy/helm/pricing-platform")).directory("/chart"), { owner: "1000:1000" })
    .withWorkdir("/apps")
    .withExec(["sed", "-i", `s/^appVersion: .*/appVersion: ${neverReleasedVersion}/`, "Chart.yaml"])
    .withExec(["helm", "unittest", "--strict", "-f", "tests/*_test.yaml", "."])
    .stdout();
}

export async function supportingChartsChecks(pipeline: Pipeline): Promise<string> {
  const placed = ["environment=staging", "location=francecentral", "nameSuffix=abc12"];
  const identifier = "00000000-0000-0000-0000-000000000000";
  const checked = await Promise.all([
    supportingChartChecks(pipeline, "azure-cluster", [...placed, "kubernetesVersion=v1.34.0", "apiServerAuthorizedRanges={203.0.113.10/32}", "premisesLink.enabled=true"]),
    supportingChartChecks(pipeline, "azure-foundations", [...placed, `subscriptionId=${identifier}`, `tenantId=${identifier}`, "clusterOidcIssuer=https://issuer.example.com/", "frontDoor.enabled=true", "frontDoor.hosts.desk=pricing.example.com"]),
    supportingChartChecks(pipeline, "azure-monitoring", [...placed, `subscriptionId=${identifier}`, "clusterOidcIssuer=https://issuer.example.com/"]),
    supportingChartChecks(pipeline, "cluster-baseline", []),
    supportingChartChecks(pipeline, "release-promotion", ["gitRepository=https://github.com/example/platform.git"]),
  ]);
  return checked.join("\n");
}

export async function supportingChartChecks(pipeline: Pipeline, name: string, values: string[]): Promise<string> {
  const chart = pipeline.source.directory(`deploy/helm/${name}`);
  const variables = values.flatMap((value) => ["--set", value]);
  const rendered = dag
    .container()
    .from(helmImage)
    .withDirectory("/chart", chart)
    .withWorkdir("/chart")
    .withExec(["helm", "lint", "--strict", ".", ...variables])
    .withExec(["helm", "template", name, ".", "--namespace", "pricing", ...variables, "--output-dir", "/rendered"])
    .directory("/rendered");
  const schemas = dag
    .container()
    .from(kubeconformImage)
    .withMountedDirectory(schemasPath, fetchedSchemas())
    .withDirectory("/rendered", rendered)
    .withExec(["/kubeconform", "-strict", "-summary", "-ignore-missing-schemas", "-kubernetes-version", chartKubernetesVersion, ...schemaLocations, "/rendered"])
    .stdout();
  return (await Promise.all([schemas, chartUnitTests(chart)])).join("\n");
}

export function managedDatabaseRoles(pipeline: Pipeline): Promise<string> {
  const server = dag
    .container()
    .from(managedDatabaseImage)
    .withEnvVariable("POSTGRES_PASSWORD", "superuser")
    .withNewFile(
      "/docker-entrypoint-initdb.d/administrator.sql",
      "CREATE ROLE platform_owner LOGIN CREATEDB CREATEROLE PASSWORD 'administrator'; CREATE DATABASE instruments OWNER platform_owner;",
    )
    .withExposedPort(5432)
    .asService({ useEntrypoint: true });
  const psql = (container: Container, user: string, password: string, ...args: string[]) =>
    container.withEnvVariable("PGUSER", user).withEnvVariable("PGPASSWORD", password).withExec(["psql", "--no-psqlrc", "--set=ON_ERROR_STOP=1", ...args]);
  const roles = ["--set=owner=instruments", "--set=runtime=instruments_runtime", "--file=/roles.sql"];
  const client = dag
    .container()
    .from(managedDatabaseImage)
    .withServiceBinding("server", server)
    .withFile("/roles.sql", pipeline.source.file("deploy/helm/pricing-platform/files/managed-database-roles.sql"))
    .withEnvVariable("PGHOST", "server")
    .withEnvVariable("PGDATABASE", "instruments")
    .withEnvVariable("OWNER_PASSWORD", "owner")
    .withEnvVariable("RUNTIME_PASSWORD", "runtime")
    .withExec(["sh", "-c", "attempts=0; until pg_isready --quiet; do attempts=$((attempts + 1)); if [ $attempts -ge 60 ]; then pg_isready; exit 1; fi; sleep 1; done"]);
  const createdTwice = psql(psql(client, "platform_owner", "administrator", ...roles), "platform_owner", "administrator", ...roles);
  const migrated = psql(createdTwice, "instruments", "owner", "--command=CREATE SCHEMA IF NOT EXISTS instruments", "--command=CREATE TABLE instruments.listings (id int)");
  const written = psql(migrated, "instruments_runtime", "runtime", "--command=INSERT INTO listings VALUES (1)", "--command=SELECT id FROM listings");
  return written
    .withExec(["psql", "--no-psqlrc", "--command=DROP TABLE listings"], { expect: ReturnType.Failure })
    .stderr();
}

export function kubernetesConfigScan(pipeline: Pipeline): Promise<string> {
  const rendered = chartWithDependencies(pipeline.source.directory("deploy/helm/pricing-platform"))
    .withExec(["helm", "template", "pricing", ".", "--set", "supplyChain.requireSignedImages=true", "--output-dir", "/rendered"])
    .directory("/rendered/pricing-platform/templates");
  const scanner = dag.container().from(trivyImage).withDirectory("/rendered", rendered);
  const scan = ["trivy", "config", "--severity", "HIGH,CRITICAL", "/rendered"];
  return scannedWithFindings(
    "trivy-kubernetes",
    scanner.withExec([...scan, "--format", "sarif", "--output", "/trivy-config.sarif"]),
    [...scan, "--exit-code", "1"],
    "/trivy-config.sarif",
  );
}
