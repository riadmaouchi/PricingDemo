import { type Container, dag, ReturnType, type Service } from "@dagger.io/dagger";
import { inPool } from "../testPool.js";
import { flakyLogLines, flakyTestsOf, lastLines, outcomeOfTrx, rerunFilterOf } from "../testReports.js";
import { parallelTestProcesses } from "./checkTools.js";
import { compiledWorkspace } from "./dotnetWorkspace.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

const dockerInDockerImage = "docker:29.10.2-dind";
const testProjectsWithTheirOwnCheck = new Set(["Pricing.Grains.Tests", "Concurrency.Tests"]);
const testProjectsNeedingContainers = [".IntegrationTests", ".ContractTests"];

export function testedInParallel(pipeline: Pipeline, projects: string[], platformArguments: (project: string) => string[] = () => [], compiled = compiledWorkspace(pipeline, )): Promise<Container[]> {
  return testedInPool(pipeline, projects.map((project) => ({ project, compiled })), platformArguments);
}

export function testedInPool(pipeline: Pipeline, runs: { project: string; compiled: Container }[], platformArguments: (project: string) => string[] = () => [], resultsDirectoryOf: (project: string) => string = (project) => `/reports/tests/${project.split("/").pop()}`): Promise<Container[]> {
  return inPool(runs, parallelTestProcesses, ({ project, compiled }) =>
    testedWithReport(compiled, project, `${project.split("/").pop()}`, resultsDirectoryOf(project), platformArguments(project)),
  );
}

export async function testedWithReport(compiled: Container, project: string, name: string, resultsDirectory: string, platformArguments: string[] = []): Promise<Container> {
  const tested = compiled.withExec(
    ["dotnet", "test", project, "-c", "Release", "--no-build", "--", ...platformArguments, "--report-trx", "--report-trx-filename", `${name}.trx`, "--results-directory", resultsDirectory],
    { expect: ReturnType.Any },
  );
  const exitCode = await tested.exitCode();
  keptReports.tests.push({ name, directory: tested.directory(resultsDirectory) });
  if (exitCode === 0) {
    return tested;
  }
  const firstAttempt = outcomeOfTrx(name, await tested.file(`${resultsDirectory}/${name}.trx`).contents().catch(() => ""));
  const rerunFilter = rerunFilterOf(firstAttempt.failedTests);
  if (rerunFilter.length > 0) {
    const rerunDirectory = `${resultsDirectory}-rerun`;
    const rerun = compiled.withExec(
      [
        "dotnet", "test", project, "-c", "Release", "--no-build", "--", ...platformArguments,
        ...rerunFilter.flatMap((test) => ["--filter-method", test]),
        "--report-trx", "--report-trx-filename", `${name}.rerun.trx`, "--results-directory", rerunDirectory,
      ],
      { expect: ReturnType.Any },
    );
    keptReports.others.push({ name: `tests/${name}-rerun`, directory: rerun.directory(rerunDirectory) });
    const rerunOutcome = outcomeOfTrx(name, await rerun.file(`${rerunDirectory}/${name}.rerun.trx`).contents().catch(() => ""));
    const flaky = flakyTestsOf(firstAttempt, rerunOutcome);
    if ((await rerun.exitCode()) === 0 && flaky.length > 0) {
      keptReports.flaky.push({ name, tests: flaky });
      console.log(flakyLogLines([{ name, tests: flaky }]).join("\n"));
      const flakyList = flaky.map((test) => "- " + test).join("\n");
      throw new Error(`${name} has flaky tests (failed, then passed when rerun alone):\n${flakyList}`);
    }
  }
  throw new Error(`${name} failed (exit code ${exitCode}):\n${lastLines(await tested.stdout(), 60)}`);
}

export async function testProjects(pipeline: Pipeline): Promise<string[]> {
  const entries = await pipeline.source.directory("tests").entries();
  return entries.map((entry) => entry.replace(/\/$/, "")).sort((left, right) => left.localeCompare(right, "en"));
}

export async function unitTestProjects(pipeline: Pipeline): Promise<string[]> {
  return (await testProjects(pipeline))
    .filter((name) => name.endsWith(".Tests") && !testProjectsWithTheirOwnCheck.has(name))
    .map((name) => `tests/${name}`);
}

export async function containerizedTestProjects(pipeline: Pipeline): Promise<string[]> {
  return (await testProjects(pipeline))
    .filter((name) => testProjectsNeedingContainers.some((suffix) => name.endsWith(suffix)))
    .map((name) => `tests/${name}`);
}

export async function coveredTestProjects(pipeline: Pipeline): Promise<string[]> {
  return [...(await unitTestProjects(pipeline)), "tests/Pricing.Grains.Tests"];
}

export function migrationsMatchTheModel(pipeline: Pipeline, compiled?: Container): Promise<string> {
  let workspace = compiled ?? compiledWorkspace(pipeline);
  for (const adapters of ["src/Instruments/Instruments.Adapters", "src/PricingParameters/PricingParameters.Adapters", "src/Positions/Positions.Adapters", "src/RequestHistory/RequestHistory.Adapters", "src/MarketNews/MarketNews.Adapters", "src/TokenLedger/TokenLedger.Adapters"]) {
    workspace = workspace.withExec(["dotnet", "ef", "migrations", "has-pending-model-changes", "--project", adapters, "--startup-project", adapters, "--configuration", "Release", "--no-build"]);
  }
  return workspace.stdout();
}

export function withTheirOwnDockerEngine(pipeline: Pipeline, workspace: Container): Container {
  return workspace
    .withEnvVariable("TESTCONTAINERS_RYUK_DISABLED", "true")
    .withServiceBinding("docker", dockerEngine())
    .withEnvVariable("DOCKER_HOST", "tcp://docker:2375")
    .withEnvVariable("TESTCONTAINERS_HOST_OVERRIDE", "docker");
}

export function dockerEngine(): Service {
  return dag
    .container()
    .from(dockerInDockerImage)
    .withEnvVariable("DOCKER_TLS_CERTDIR", "")
    .withMountedCache("/var/lib/docker", dag.cacheVolume("integration-docker-engine"))
    .withExposedPort(2375)
    .asService({ args: ["dockerd", "--host=tcp://0.0.0.0:2375", "--tls=false", "--registry-mirror=https://mirror.gcr.io"], useEntrypoint: true, insecureRootCapabilities: true });
}
