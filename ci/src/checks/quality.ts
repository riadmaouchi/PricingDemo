import { type Secret, type Socket } from "@dagger.io/dagger";
import { webWorkspace } from "./deskWorkspace.js";
import { containerizedTestProjects, coveredTestProjects, migrationsMatchTheModel, testedInParallel, testedInPool, testedWithReport, withTheirOwnDockerEngine } from "./dotnetTests.js";
import { compiledWorkspace, dotnetWorkspace } from "./dotnetWorkspace.js";
import type { Pipeline } from "./pipeline.js";
import { ciModuleWorkspace, engWorkspace } from "./pipelineTools.js";

const qualityExclusions = [
  "**/Persistence/Migrations/**",
  "web/packages/desk-kit/src/wire/*.generated.ts",
  "web/packages/desk-kit/src/components/ui/**",
  "deploy/cluster-api/local-path-storage.yaml",
  "**/bin/**",
  "**/obj/**",
  "web/coverage/**",
];

const qualityTestInclusions = ["web/e2e/**", "web/browser/**", "web/stories-visual/**", "web/{packages,apps}/*/src/**/*.test.ts", "web/{packages,apps}/*/src/**/*.test.tsx", "web/{packages,apps}/*/src/**/*.testkit.ts", "web/integration/**", "web/testSetup*.ts", "ci/test/**", "eng/test/**", "tests/TestCalendar/**"];
const isTested = (project: string, testedProjects: string) => testedProjects === "*" || testedProjects.split(",").includes(project);
function analysedRevisionOf(pullRequest: string, pullRequestBranch: string, pullRequestBase: string, branch: string): string[] {
  if (pullRequest) {
    return [`/d:sonar.pullrequest.key=${pullRequest}`, `/d:sonar.pullrequest.branch=${pullRequestBranch}`, `/d:sonar.pullrequest.base=${pullRequestBase}`];
  }
  return branch ? [`/d:sonar.branch.name=${branch}`] : [];
}

const quotedForTheShell = (argument: string) => ["'", argument, "'"].join("");

export async function unitTests(pipeline: Pipeline): Promise<string> {
  const tested = await testedInParallel(pipeline, await coveredTestProjects(pipeline));
  return `${tested.length} unit test projects passed`;
}

export async function everyTest(pipeline: Pipeline, testedProjects = "*"): Promise<string> {
  const compiled = compiledWorkspace(pipeline);
  const containerizedProjects = await containerizedTestProjects(pipeline);
  const projects = [...containerizedProjects, ...(await coveredTestProjects(pipeline))].filter((project) => isTested(project, testedProjects));
  const withDockerEngine = withTheirOwnDockerEngine(pipeline, compiled);
  const [tested, migrations] = await Promise.all([
    testedInPool(pipeline, projects.map((project) => ({ project, compiled: containerizedProjects.includes(project) ? withDockerEngine : compiled }))),
    migrationsMatchTheModel(pipeline, compiled),
  ]);
  return `${tested.length} test projects passed\n${migrations}`;
}

export async function qualityAnalysis(pipeline: Pipeline, token: Secret, pullRequest = "", pullRequestBranch = "", pullRequestBase = "", branch = "", testedProjects = "*"): Promise<string> {
  const coverageOf = (project: string) => `/coverage/${project.split("/").pop()}`;
  const analysis = [
    "/k:riadmaouchi_PricingDemo",
    "/o:riadmaouchi",
    "/d:sonar.host.url=https://sonarcloud.io",
    "/d:sonar.qualitygate.wait=true",
    "/d:sonar.cs.vscoveragexml.reportsPaths=/coverage/**/*.xml",
    "/d:sonar.javascript.lcov.reportPaths=web/coverage/lcov.info,ci-coverage.info,eng-coverage.info",
    "/d:sonar.coverage.exclusions=ci/src/index.ts,ci/src/checks/*.ts,ci/cli/*.ts,ci/plan/*Command.ts,ci/plan/pipelineFiles.ts,ci/budget/stageBudgetCommand.ts,eng/*Command.ts,src/Platform/AppHost/**,web/vite.config.ts,web/vitest.browser.config.ts,site/**,web/playwright.stories.config.ts,web/src/main.tsx,web/src/client/main.tsx,web/scripts/check-*.mjs",
    `/d:sonar.exclusions=${qualityExclusions.join(",")}`,
    `/d:sonar.test.inclusions=${qualityTestInclusions.join(",")}`,
    ...analysedRevisionOf(pullRequest, pullRequestBranch, pullRequestBase, branch),
  ];
  const scanned = dotnetWorkspace(pipeline)
    .withSecretVariable("SONAR_TOKEN", token)
    .withExec(["sh", "-c", `dotnet sonarscanner begin ${analysis.map(quotedForTheShell).join(" ")} "/d:sonar.token=$SONAR_TOKEN"`])
    .withExec(["dotnet", "build", "PricingDemo.slnx", "-c", "Release", "--no-restore"]);
  const deskCoverage = webWorkspace(pipeline)
    .withExec(["npm", "run", "test:coverage"])
    .withExec(["sh", "-c", String.raw`awk -v RS='end_of_record\n' -v ORS='end_of_record\n' '!/SF:[^\n]*(testkit|testSetup)/' coverage/lcov.info | sed 's|^SF:|SF:web/|' > coverage/lcov.sonar && mv coverage/lcov.sonar coverage/lcov.info`])
    .directory("/web/coverage");
  const moduleCoverage = ciModuleWorkspace(pipeline)
    .withExec(["sh", "-c", "node --test --experimental-test-coverage --test-reporter=lcov --test-reporter-destination=/ci-coverage.info test/*.test.ts && sed -i 's|^SF:|SF:ci/|' /ci-coverage.info"])
    .file("/ci-coverage.info");
  const engCoverage = engWorkspace(pipeline)
    .withExec(["sh", "-c", "node --test --experimental-test-coverage --test-reporter=lcov --test-reporter-destination=/eng-coverage.info eng/test/*.test.ts"])
    .file("/eng-coverage.info");
  const otherCoverage = Promise.all([deskCoverage.sync(), moduleCoverage.sync(), engCoverage.sync()]);
  otherCoverage.catch(() => undefined);
  const withCoverage = () => ["--coverage", "--coverage-output-format", "xml"];
  const unitProjects = await coveredTestProjects(pipeline);
  const containerizedProjects = await containerizedTestProjects(pipeline);
  const projects = [...containerizedProjects, ...unitProjects].filter((project) => isTested(project, testedProjects));
  const withDockerEngine = withTheirOwnDockerEngine(pipeline, scanned);
  const migrations = migrationsMatchTheModel(pipeline, scanned);
  migrations.catch(() => undefined);
  const tested = await testedInPool(pipeline, 
    projects.map((project) => ({ project, compiled: containerizedProjects.includes(project) ? withDockerEngine : scanned })),
    withCoverage,
    coverageOf,
  );
  await migrations;
  await otherCoverage;
  const covered = projects.reduce(
    (container, project, index) => container.withDirectory(coverageOf(project), tested[index].directory(coverageOf(project))),
    scanned
      .withDirectory("/workspace/web/coverage", deskCoverage)
      .withFile("/workspace/ci-coverage.info", moduleCoverage)
      .withFile("/workspace/eng-coverage.info", engCoverage),
  );
  return covered.withExec(["sh", "-c", 'dotnet sonarscanner end "/d:sonar.token=$SONAR_TOKEN"']).stdout();
}

export function grainTests(pipeline: Pipeline): Promise<string> {
  return compiledWorkspace(pipeline).withExec(["dotnet", "test", "tests/Pricing.Grains.Tests", "-c", "Release", "--no-build"]).stdout();
}

export async function integrationTests(pipeline: Pipeline, dockerSocket?: Socket, testcontainersHost = "host.docker.internal", dockerHost = "", onlyProject = "", withOwnDockerEngine = false): Promise<string> {
  let workspace = compiledWorkspace(pipeline).withEnvVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
  if (withOwnDockerEngine) {
    workspace = withTheirOwnDockerEngine(pipeline, workspace);
  } else {
    workspace = workspace.withEnvVariable("TESTCONTAINERS_HOST_OVERRIDE", testcontainersHost);
    workspace = dockerHost
      ? workspace.withEnvVariable("DOCKER_HOST", dockerHost)
      : workspace.withUnixSocket("/var/run/docker.sock", dockerSocket!);
  }
  const outputs: string[] = [];
  for (const project of (await containerizedTestProjects(pipeline)).filter((candidate) => !onlyProject || candidate.endsWith(onlyProject))) {
    const name = `${project.split("/").pop()}`;
    workspace = await testedWithReport(workspace, project, name, `/reports/tests/${name}`);
    outputs.push(await workspace.stdout());
  }
  return outputs.join("\n");
}
