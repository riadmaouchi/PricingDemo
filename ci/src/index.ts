import { argument, type Container, type Directory, dag, type File, func, object, type Platform, ReturnType, type Secret, type Service, type Socket } from "@dagger.io/dagger";
import { findingsByFile, generatedSources, inspectedFilesOf, verdictOf } from "./codeInspection.js";
import { discoveredTests, inPool, testCountOf } from "./testPool.js";
import { mergedSarif } from "./sarifReports.js";
import {
  deskFilesToRerun,
  failedDeskTestsOf,
  flakyLogLines,
  type FlakyTests,
  flakyTestsOf,
  groupSummary,
  lastLines,
  outcomeOfTrx,
  rerunFilterOf,
  stabilityReport,
  type TestRunOutcome,
  unstableTestsOf,
} from "./testReports.js";
import { type OpenIssue, openWatchIssueOf, watchReportRequests } from "./watchReport.js";
import { prereleasePackagesOf, prereleaseVerdict, stableReleaseOf } from "./prereleasePackages.js";
import { isolationConfigFile, type MutationTarget, mutatedFileNameOf, mutatePatternOf, mutationScopeOf, mutationSessionsPerTarget, strykerConfigOf, strykerOptionsOf } from "./mutationScope.js";
import { benchmarkFilterOf } from "./benchmarkFilter.js";
import { reproducibilityVerdict } from "./reproducibility.js";
import { explorationStrategyOf } from "./concurrencyExploration.js";
import { installedWithPodReports, referenceDataReconciledOnce, smokeTestsWithPlatformReport } from "./platformInstall.js";
import { k3sRegistries, platformImageReference, platformImageRegistry } from "./platformRegistry.js";
import { ciImageReferencesOf, registryOfReference, reuseSummaryOf } from "./ciImages.js";
import { storyReferencesVerdict } from "./storyReferences.js";

const dotnetSdkImage = "mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d";
const nativeAotSdkImage = "mcr.microsoft.com/dotnet/sdk:11.0.101-resolute-aot@sha256:a0a791b4c4c8256cd3dcb83006c110222cfdd806fbce556604ccf8da02b24bff";
const chiseledAspnetVersion = "11.0.1";
const rustImage = "rust:1.100.1-slim-trixie@sha256:bdf548b9314415469f081d13981d641e7720fb716ca288af2006993cdf8fd819";
const nodeImage = "node:26.15.0-alpine@sha256:86e5f875d14818ce8131f24a3e8936c20694140045b8f03b645e60534852424e";
const nginxImage = "nginxinc/nginx-unprivileged:1.31.7-alpine-slim@sha256:a8cb0f33d51fa107c96fd2bd3a71aaf564ec131e9d2bdf8700944f0ed8b170d7";
const spectralImage = "stoplight/spectral:6.17.1";
const oasdiffImage = "tufin/oasdiff:v1.44.0";
const bufImage = "bufbuild/buf:1.76.0";
const helmImage = "alpine/helm:4.3.3";
const kubeconformImage = "ghcr.io/yannh/kubeconform:v0.8.0";
const trivyImage = "aquasec/trivy:0.77.0";
const prometheusImage = "prom/prometheus:v3.17.0@sha256:a6f2ddb4d32d78318cb4b13444db5bc15121785be19b74599ae1067a9a20761c";
const dockerInDockerImage = "docker:29.10.2-dind";
const gitleaksImage = "zricethezav/gitleaks:v8.30.1";
const osvScannerImage = "ghcr.io/google/osv-scanner:v2.7.1";
const shellcheckImage = "koalaman/shellcheck:v0.11.0@sha256:61862eba1fcf09a484ebcc6feea46f1782532571a34ed51fedf90dd25f925a8d";
const semgrepImage = "semgrep/semgrep:1.189.0";
const syftImage = "anchore/syft:v1.57.2";
const cosignImage = "ghcr.io/sigstore/cosign/cosign:v3.1.6";
const managedDatabaseImage = "postgres:18-alpine@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5";
const customResourceSchemas = "https://raw.githubusercontent.com/datreeio/CRDs-catalog/main/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json";
const helmUnitTestImage = "helmunittest/helm-unittest:4.3.2-1.3.0";
const helmfileImage = "ghcr.io/helmfile/helmfile:v1.9.0";
const k6Image = "grafana/k6:2.4.0";
const registryImage = "registry:3.0.0@sha256:6c5666b861f3505b116bb9aa9b25175e71210414bd010d92035ff64018f9457e";
const k3sImage = "rancher/k3s:v1.34.1-k3s1@sha256:5e0707cfd1239b358ef73f3254bc3eadc027dd30cd5ec6ca41e29e47652a1b8c";
const k3sServerCommand =
  "k3s server --bind-address $(ip route | grep src | awk '{print $NF}') --disable traefik --disable metrics-server --egress-selector-mode=disabled --cluster-init";
const craneImage = "gcr.io/go-containerregistry/crane:v0.22.1@sha256:1f968817b95790bed063f71175aa6b8ff879fa17064020415f3e18bb6e6a36e1";
const simulatedPlatformImageTag = "local";
const playwrightImage = "mcr.microsoft.com/playwright:v1.66.0-noble@sha256:34fd38488e4367bb217f88795119f8f07eb2822ee8684d7f24d3430945319bbe";
const deskNodeOnDebianImage = "node:26.15.0-bookworm-slim@sha256:4a5807762790d6e489c993634938788d597859e636be4c5219f4f3690119ba2f";
const simulatedPlatformHost = "pricing.localtest.me";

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
const parallelTestProcesses = 4;
const deskPackagesInstalled = [
  "sh",
  "-c",
  "for attempt in 1 2 3; do npm ci --ignore-scripts --engine-strict && node scripts/check-native-packages.mjs && exit 0; done; exit 1",
];
const isTested = (project: string, testedProjects: string) => testedProjects === "*" || testedProjects.split(",").includes(project);
const keptReports: {
  tests: { name: string; directory: Directory }[];
  others: { name: string; directory: Directory }[];
  sarif: { name: string; file: File }[];
  flaky: FlakyTests[];
} = { tests: [], others: [], sarif: [], flaky: [] };
let deskTestedOnce: Promise<Container> | undefined;
let writtenStoryReferences: Directory | undefined;
let storyReferenceDifferences: Directory | undefined;
const mutationFailureOf = (output: string) =>
  output.split("\n").filter((line) => /mutation score|breaking threshold/i.test(line)).slice(-2).join("\n") || "desk mutation failed";

const testProjectsWithTheirOwnCheck = new Set(["Pricing.Grains.Tests", "Concurrency.Tests"]);
const testProjectsNeedingContainers = [".IntegrationTests", ".ContractTests"];

const containerizedServices = [
  { project: "src/Instruments/Instruments.Api", image: "instruments-api" },
  { project: "src/PricingParameters/PricingParameters.Api", image: "pricing-parameters-api" },
  { project: "src/Positions/Positions.Api", image: "positions-api" },
  { project: "src/RequestHistory/RequestHistory.Api", image: "request-history-api" },
  { project: "src/MarketHistory/MarketHistory.Recorder", image: "market-history-recorder" },
  { project: "src/MarketData/MarketData.Feeder", image: "market-data-feeder", nativeAot: true },
  { project: "src/Pricing/Pricing.Silo", image: "pricing-silo" },
  { project: "src/TraderAgent/TraderAgent.Api", image: "trader-agent-api" },
  { project: "src/MarketNews/MarketNews.Api", image: "market-news-api" },
  { project: "src/Quoting/Quoting.Backtester", image: "quoting-backtester" },
  { project: "src/Gateway/Gateway", image: "gateway" },
];

const apiDocuments = ["instruments-api.json", "pricing-parameters-api.json", "positions-api.json", "request-history-api.json", "trader-agent-api.json", "market-news-api.json", "quoting-backtester.json"];

const checkGroups = ["quality", "concurrency", "mutation", "desk", "images", "deployment", "platform", "contracts", "static", "benchmarks", "watches"];

function filesOfEachImage(printed: string, kind: string): Directory {
  return Object.entries(JSON.parse(printed) as Record<string, unknown>).reduce(
    (directory, [image, document]) => directory.withNewFile(`${image}.${kind}.json`, `${JSON.stringify(document, null, 2)}\n`),
    dag.directory(),
  );
}

async function previouslyBuiltImage(reference: string | undefined, username: string, token: Secret | undefined): Promise<Container | null> {
  if (reference === undefined || token === undefined) {
    return null;
  }
  try {
    return await dag.container().withRegistryAuth(registryOfReference(reference), username, token).from(reference).sync();
  } catch {
    return null;
  }
}

function registryHostOf(registry: string): string {
  return registry.split("/")[0] ?? registry;
}

function analysedRevisionOf(pullRequest: string, pullRequestBranch: string, pullRequestBase: string, branch: string): string[] {
  if (pullRequest) {
    return [`/d:sonar.pullrequest.key=${pullRequest}`, `/d:sonar.pullrequest.branch=${pullRequestBranch}`, `/d:sonar.pullrequest.base=${pullRequestBase}`];
  }
  return branch ? [`/d:sonar.branch.name=${branch}`] : [];
}

const quotedForTheShell = (argument: string) => ["'", argument, "'"].join("");

function acceptedBreakingChange(breaking: unknown): string {
  return `breaking change declared by the title of the change (\`!\`), accepted:\n${breaking instanceof Error ? breaking.message : String(breaking)}`;
}

@object()
export class PricingPlatform {
  source: Directory;

  private auditsPackagesOnRestore = true;

  private buildsARelease = false;

  constructor(
    @argument({ defaultPath: "/", ignore: [
        "**/bin",
        "**/obj",
        "**/node_modules",
        "**/TestResults",
        "**/StrykerOutput",
        ".idea",
        ".vs",
        ".local",
        ".contract-baseline",
        "artifacts",
        "web/dist",
        "web/coverage",
        "web/reports",
        "web/test-results",
        "web/playwright-report",
        "site/dist",
        "site/.astro",
        "ci/sdk",
        "deploy/helm/*/charts/*.tgz",
        "desktop/target",
      ] })
    source: Directory,
  ) {
    this.source = source;
  }

  @func()
  dotnetWorkspace(sdkImage = dotnetSdkImage, platform?: Platform): Container {
    return dag
      .container(platform ? { platform } : {})
      .from(sdkImage)
      .withEnvVariable("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
      .withEnvVariable("DOTNET_NOLOGO", "1")
      .withEnvVariable("DOTNET_ROLL_FORWARD", "Major")
      .withEnvVariable("NuGetAudit", this.auditsPackagesOnRestore ? "true" : "false")
      .withMountedCache("/root/.nuget/packages", dag.cacheVolume(sdkImage === dotnetSdkImage ? "nuget-packages" : "nuget-packages-native-aot"))
      .withDirectory("/workspace", this.source)
      .withWorkdir("/workspace")
      .withExec(["dotnet", "tool", "restore"])
      .withEnvVariable("ContinuousIntegrationBuild", "true")
      .withExec(["dotnet", "restore", "PricingDemo.slnx", "--locked-mode"])
      .withEnvVariable("PlatformRelease", this.buildsARelease ? "true" : "false");
  }

  @func()
  compiledWorkspace(): Container {
    return this.dotnetWorkspace().withExec(["dotnet", "build", "PricingDemo.slnx", "-c", "Release", "--no-restore"]);
  }

  @func()
  build(): Promise<string> {
    return this.compiledWorkspace().stdout();
  }

  @func()
  async buildGate(): Promise<string> {
    const [dotnet, desk] = await Promise.all([
      this.compiledWorkspace().stdout(),
      this.webWorkspace().withExec(["npx", "tsc", "-p", ".", "--noEmit"]).stdout(),
    ]);
    return `${lastLines(dotnet, 5)}\n${desk}desk types checked`;
  }

  private testedInParallel(projects: string[], platformArguments: (project: string) => string[] = () => [], compiled = this.compiledWorkspace()): Promise<Container[]> {
    return this.testedInPool(projects.map((project) => ({ project, compiled })), platformArguments);
  }

  private testedInPool(
    runs: { project: string; compiled: Container }[],
    platformArguments: (project: string) => string[] = () => [],
    resultsDirectoryOf: (project: string) => string = (project) => `/reports/tests/${project.split("/").pop()}`,
  ): Promise<Container[]> {
    return inPool(runs, parallelTestProcesses, ({ project, compiled }) =>
      this.testedWithReport(compiled, project, `${project.split("/").pop()}`, resultsDirectoryOf(project), platformArguments(project)),
    );
  }

  private async testedWithReport(compiled: Container, project: string, name: string, resultsDirectory: string, platformArguments: string[] = []): Promise<Container> {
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

  @func()
  async checkGroupReports(
    group: string,
    dockerSocket?: Socket,
    testcontainersHost = "host.docker.internal",
    contractBaseline?: Directory,
    mutatedProjects = "*",
    mutatedFiles = "*",
    inspectsCode = true,
    deskMutation = true,
    auditsDependencies = true,
    qualityToken?: Secret,
    pullRequest = "",
    pullRequestBranch = "",
    pullRequestBase = "",
    branch = "",
    explorationIterations = 300,
    breakingChangeDeclared = false,
    testedProjects = "*",
    benchmarkClasses = "",
    ciImages = "",
    ciImagesUsername = "",
    ciImagesToken?: Secret,
  ): Promise<Directory> {
    let passed = true;
    let detail: string;
    try {
      detail = await this.checkGroup(
        group, dockerSocket, testcontainersHost, contractBaseline, mutatedProjects, mutatedFiles, inspectsCode, deskMutation, auditsDependencies,
        qualityToken, pullRequest, pullRequestBranch, pullRequestBase, branch, explorationIterations, breakingChangeDeclared, testedProjects, benchmarkClasses,
        ciImages, ciImagesUsername, ciImagesToken,
      );
    } catch (groupError) {
      passed = false;
      detail = groupError instanceof Error ? groupError.message : String(groupError);
    }
    let reports = dag.directory();
    const outcomes: TestRunOutcome[] = [];
    for (const { name, directory } of keptReports.tests) {
      reports = reports.withDirectory(`tests/${name}`, directory, { include: ["**/*.trx"] });
      const trx = directory.file(`${name}.trx`);
      outcomes.push(outcomeOfTrx(name, await trx.contents().catch(() => "")));
    }
    for (const { name, directory } of keptReports.others) {
      reports = reports.withDirectory(name, directory);
    }
    const findings = mergedSarif(await Promise.all(keptReports.sarif.map(async ({ name, file }) => ({ name, sarif: await file.contents() }))));
    if (findings) {
      reports = reports.withNewFile("sarif/findings.sarif", findings);
    }
    return reports.withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary(group, passed, detail, outcomes, keptReports.flaky));
  }

  async testProjects(): Promise<string[]> {
    const entries = await this.source.directory("tests").entries();
    return entries.map((entry) => entry.replace(/\/$/, "")).sort();
  }

  async unitTestProjects(): Promise<string[]> {
    return (await this.testProjects())
      .filter((name) => name.endsWith(".Tests") && !testProjectsWithTheirOwnCheck.has(name))
      .map((name) => `tests/${name}`);
  }

  async containerizedTestProjects(): Promise<string[]> {
    return (await this.testProjects())
      .filter((name) => testProjectsNeedingContainers.some((suffix) => name.endsWith(suffix)))
      .map((name) => `tests/${name}`);
  }

  @func()
  private async coveredTestProjects(): Promise<string[]> {
    return [...(await this.unitTestProjects()), "tests/Pricing.Grains.Tests"];
  }

  @func()
  async timeTravelTests(daysAhead = 365, onlyProject = ""): Promise<string> {
    const travelling = this.compiledWorkspace().withEnvVariable("PRICING_TESTS_DAYS_AHEAD", `${daysAhead}`);
    const projects = onlyProject ? [onlyProject] : await this.coveredTestProjects();
    const tested = await this.testedInPool(projects.map((project) => ({ project, compiled: travelling })));
    return `${tested.length} test projects passed ${daysAhead} days ahead`;
  }

  @func()
  async stabilityTests(repetitions = 3): Promise<string> {
    const compiled = this.compiledWorkspace();
    const projects = await this.coveredTestProjects();
    const failedTestsPerRepetition: string[][] = [];
    for (let repetition = 1; repetition <= repetitions; repetition++) {
      const outcomes = await inPool(projects, parallelTestProcesses, async (project) => {
        const name = project.split("/").pop() ?? project;
        const resultsDirectory = `/reports/stability/${repetition}/${name}`;
        const tested = compiled.withExec(
          ["dotnet", "test", project, "-c", "Release", "--no-build", "--", "--report-trx", "--report-trx-filename", `${name}.trx`, "--results-directory", resultsDirectory],
          { expect: ReturnType.Any },
        );
        await tested.exitCode();
        keptReports.others.push({ name: `stability/${repetition}/${name}`, directory: tested.directory(resultsDirectory) });
        return outcomeOfTrx(name, await tested.file(`${resultsDirectory}/${name}.trx`).contents().catch(() => ""));
      });
      failedTestsPerRepetition.push(outcomes.flatMap((outcome) => outcome.failedTests.map((test) => `${outcome.name}: ${test}`)));
    }
    const unstable = unstableTestsOf(failedTestsPerRepetition);
    const alwaysFailing = [...new Set(failedTestsPerRepetition.flat())].filter((test) => failedTestsPerRepetition.every((failed) => failed.includes(test))).sort((left, right) => left.localeCompare(right));
    const report = stabilityReport(repetitions, unstable, alwaysFailing);
    if (unstable.length > 0 || alwaysFailing.length > 0) {
      throw new Error(report);
    }
    return report;
  }

  async unitTests(): Promise<string> {
    const tested = await this.testedInParallel(await this.coveredTestProjects());
    return `${tested.length} unit test projects passed`;
  }

  @func()
  async everyTest(testedProjects = "*"): Promise<string> {
    const compiled = this.compiledWorkspace();
    const containerizedProjects = await this.containerizedTestProjects();
    const projects = [...containerizedProjects, ...(await this.coveredTestProjects())].filter((project) => isTested(project, testedProjects));
    const withDockerEngine = this.withTheirOwnDockerEngine(compiled);
    const [tested, migrations] = await Promise.all([
      this.testedInPool(projects.map((project) => ({ project, compiled: containerizedProjects.includes(project) ? withDockerEngine : compiled }))),
      this.migrationsMatchTheModel(compiled),
    ]);
    return `${tested.length} test projects passed\n${migrations}`;
  }

  @func()
  async qualityAnalysis(token: Secret, pullRequest = "", pullRequestBranch = "", pullRequestBase = "", branch = "", testedProjects = "*"): Promise<string> {
    const coverageOf = (project: string) => `/coverage/${project.split("/").pop()}`;
    const analysis = [
      "/k:riadmaouchi_PricingDemo",
      "/o:riadmaouchi",
      "/d:sonar.host.url=https://sonarcloud.io",
      "/d:sonar.qualitygate.wait=true",
      "/d:sonar.cs.vscoveragexml.reportsPaths=/coverage/**/*.xml",
      "/d:sonar.javascript.lcov.reportPaths=web/coverage/lcov.info,ci-coverage.info,eng-coverage.info",
      "/d:sonar.coverage.exclusions=ci/src/index.ts,ci/cli/*.ts,ci/plan/*Command.ts,ci/budget/stageBudgetCommand.ts,eng/*Command.ts,src/Platform/AppHost/**,web/vite.config.ts,web/vitest.browser.config.ts,site/**,web/playwright.stories.config.ts,web/src/main.tsx,web/src/client/main.tsx,web/scripts/check-*.mjs",
      `/d:sonar.exclusions=${qualityExclusions.join(",")}`,
      `/d:sonar.test.inclusions=${qualityTestInclusions.join(",")}`,
      ...analysedRevisionOf(pullRequest, pullRequestBranch, pullRequestBase, branch),
    ];
    const scanned = this.dotnetWorkspace()
      .withSecretVariable("SONAR_TOKEN", token)
      .withExec(["sh", "-c", `dotnet sonarscanner begin ${analysis.map(quotedForTheShell).join(" ")} "/d:sonar.token=$SONAR_TOKEN"`])
      .withExec(["dotnet", "build", "PricingDemo.slnx", "-c", "Release", "--no-restore"]);
    const deskCoverage = this.webWorkspace()
      .withExec(["npm", "run", "test:coverage"])
      .withExec(["sh", "-c", String.raw`awk -v RS='end_of_record\n' -v ORS='end_of_record\n' '!/SF:[^\n]*(testkit|testSetup)/' coverage/lcov.info | sed 's|^SF:|SF:web/|' > coverage/lcov.sonar && mv coverage/lcov.sonar coverage/lcov.info`])
      .directory("/web/coverage");
    const moduleCoverage = this.ciModuleWorkspace()
      .withExec(["sh", "-c", "node --test --experimental-test-coverage --test-reporter=lcov --test-reporter-destination=/ci-coverage.info test/*.test.ts && sed -i 's|^SF:|SF:ci/|' /ci-coverage.info"])
      .file("/ci-coverage.info");
    const engCoverage = this.engWorkspace()
      .withExec(["sh", "-c", "node --test --experimental-test-coverage --test-reporter=lcov --test-reporter-destination=/eng-coverage.info eng/test/*.test.ts"])
      .file("/eng-coverage.info");
    const otherCoverage = Promise.all([deskCoverage.sync(), moduleCoverage.sync(), engCoverage.sync()]);
    otherCoverage.catch(() => undefined);
    const withCoverage = () => ["--coverage", "--coverage-output-format", "xml"];
    const unitProjects = await this.coveredTestProjects();
    const containerizedProjects = await this.containerizedTestProjects();
    const projects = [...containerizedProjects, ...unitProjects].filter((project) => isTested(project, testedProjects));
    const withDockerEngine = this.withTheirOwnDockerEngine(scanned);
    const migrations = this.migrationsMatchTheModel(scanned);
    migrations.catch(() => undefined);
    const tested = await this.testedInPool(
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

  @func()
  migrationsMatchTheModel(compiled?: Container): Promise<string> {
    let workspace = compiled ?? this.compiledWorkspace();
    for (const adapters of ["src/Instruments/Instruments.Adapters", "src/PricingParameters/PricingParameters.Adapters", "src/Positions/Positions.Adapters", "src/RequestHistory/RequestHistory.Adapters", "src/MarketNews/MarketNews.Adapters"]) {
      workspace = workspace.withExec(["dotnet", "ef", "migrations", "has-pending-model-changes", "--project", adapters, "--startup-project", adapters, "--configuration", "Release", "--no-build"]);
    }
    return workspace.stdout();
  }

  @func()
  grainTests(): Promise<string> {
    return this.compiledWorkspace().withExec(["dotnet", "test", "tests/Pricing.Grains.Tests", "-c", "Release", "--no-build"]).stdout();
  }

  @func()
  async concurrencyTests(explorationIterations = 300): Promise<string> {
    const compiled = this.compiledWorkspace()
      .withEnvVariable("CONCURRENCY_EXPLORATION_ITERATIONS", `${explorationIterations}`)
      .withEnvVariable("CONCURRENCY_EXPLORATION_STRATEGY", explorationStrategyOf(explorationIterations));
    const project = "tests/Concurrency.Tests";
    const scenarioClass = "Concurrency.Tests.ConcurrencyScenariosTests";
    const scenarios = discoveredTests(await compiled.withExec(["dotnet", "test", project, "-c", "Release", "--no-build", "--list-tests"]).stdout(), scenarioClass);
    if (scenarios.length === 0) {
      throw new Error(`No Coyote scenario discovered in ${scenarioClass}.`);
    }
    const runs = [...scenarios.map((scenario) => ({ filter: ["--filter-method", scenario], expected: (count: number) => count === 1 })), { filter: ["--filter-not-class", scenarioClass], expected: (count: number) => count > 0 }];
    const explored = await inPool(runs, parallelTestProcesses, async ({ filter, expected }) => {
      const name = filter[0] === "--filter-method" ? `${filter[1].split(".").pop()}` : "Concurrency.Tests.Others";
      const summary = await (await this.testedWithReport(compiled, project, name, `/reports/tests/${name}`, filter)).stdout();
      if (!expected(testCountOf(summary))) {
        throw new Error(`Concurrency tests ${filter.join(" ")} ran ${testCountOf(summary)} tests:\n${summary}`);
      }
      return summary;
    });
    return `${scenarios.length} Coyote scenarios explored with ${explorationIterations} iterations each (${explorationStrategyOf(explorationIterations)} strategy), ${parallelTestProcesses} at a time\n${explored.join("\n")}`;
  }

  @func()
  async integrationTests(
    dockerSocket?: Socket,
    testcontainersHost = "host.docker.internal",
    dockerHost = "",
    onlyProject = "",
    withOwnDockerEngine = false,
  ): Promise<string> {
    let workspace = this.compiledWorkspace().withEnvVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
    if (withOwnDockerEngine) {
      workspace = this.withTheirOwnDockerEngine(workspace);
    } else {
      workspace = workspace.withEnvVariable("TESTCONTAINERS_HOST_OVERRIDE", testcontainersHost);
      workspace = dockerHost
        ? workspace.withEnvVariable("DOCKER_HOST", dockerHost)
        : workspace.withUnixSocket("/var/run/docker.sock", dockerSocket!);
    }
    const outputs: string[] = [];
    for (const project of (await this.containerizedTestProjects()).filter((candidate) => !onlyProject || candidate.endsWith(onlyProject))) {
      const name = `${project.split("/").pop()}`;
      workspace = await this.testedWithReport(workspace, project, name, `/reports/tests/${name}`);
      outputs.push(await workspace.stdout());
    }
    return outputs.join("\n");
  }

  private withTheirOwnDockerEngine(workspace: Container): Container {
    return workspace
      .withEnvVariable("TESTCONTAINERS_RYUK_DISABLED", "true")
      .withServiceBinding("docker", this.dockerEngine())
      .withEnvVariable("DOCKER_HOST", "tcp://docker:2375")
      .withEnvVariable("TESTCONTAINERS_HOST_OVERRIDE", "docker");
  }

  private dockerEngine(): Service {
    return dag
      .container()
      .from(dockerInDockerImage)
      .withEnvVariable("DOCKER_TLS_CERTDIR", "")
      .withMountedCache("/var/lib/docker", dag.cacheVolume("integration-docker-engine"))
      .withExposedPort(2375)
      .asService({ args: ["dockerd", "--host=tcp://0.0.0.0:2375", "--tls=false", "--registry-mirror=https://mirror.gcr.io"], useEntrypoint: true, insecureRootCapabilities: true });
  }

  @func()
  async mutationTests(projects = "*", files = "*"): Promise<Directory> {
    const workspace = this.dotnetWorkspace();
    const named = new Set(projects.split(",").map((project) => project.trim()).filter((project) => project.length > 0));
    const sources = await this.source.glob("src/**/*.cs");
    const sourceOf = (target: MutationTarget, name: string) =>
      sources.find((path) => path.endsWith(`/${mutatedFileNameOf(name)}`) && path.includes(`/${target.project.replace(/\.csproj$/, "")}/`));
    const scoped = await Promise.all((named.has("*")
      ? await this.mutationTargets()
      : (await this.mutationTargets()).filter(
          (target) => named.has(target.project.replace(/\.csproj$/, "")) || named.has(target.testProject.split("/").pop() ?? ""),
        )
    ).map(async (target) => {
      const scope = mutationScopeOf(target, files);
      const patterns = await Promise.all(
        (scope.kind === "files" ? scope.names : []).flatMap((name) => {
          const path = sourceOf(target, name);
          return path === undefined ? [] : [this.source.file(path).contents().then((source) => mutatePatternOf(name, source))];
        }),
      );
      return { target, mutate: patterns.flatMap((pattern) => ["--mutate", pattern]), runs: scope.kind === "wholeProject" || patterns.length > 0 };
    }));
    const targets = scoped.filter((entry) => entry.runs).map((entry) => entry.target);
    const mutatedFilesOf = (project: string): string[] => scoped.find((entry) => entry.target.project === project)?.mutate ?? [];
    const mutated = await Promise.all(
      targets.map((target) => {
        const config = strykerConfigOf(target);
        return (config === null ? workspace : workspace.withNewFile(`/workspace/${target.testProject}/${isolationConfigFile}`, config))
          .withWorkdir(`/workspace/${target.testProject}`)
          .withExec(
            [
              "dotnet", "stryker", "--project", target.project, ...strykerOptionsOf(target), "--concurrency", String(mutationSessionsPerTarget(parallelTestProcesses, targets.length)),
              "--reporter", "html", "--reporter", "json", "--reporter", "progress", "--output", `/mutation/${target.project}`, ...mutatedFilesOf(target.project),
            ],
            { expect: ReturnType.Any },
          )
          .sync();
      }),
    );
    const reports = mutated.reduce(
      (kept, container, index) => kept.withDirectory(targets[index].project, container.directory(`/mutation/${targets[index].project}`)),
      dag.directory(),
    );
    keptReports.others.push({ name: "mutation", directory: reports });
    const exitCodes = await Promise.all(mutated.map((container) => container.exitCode()));
    const belowTheirFloor = targets.filter((_, index) => exitCodes[index] !== 0).map((target) => `${target.project} (floor ${target.breakAt ?? 80})`);
    if (belowTheirFloor.length > 0) {
      throw new Error(`mutation score below the floor of ${belowTheirFloor.join(", ")}; the HTML and JSON reports of every project are in the mutation reports`);
    }
    return reports;
  }

  @func()
  benchmarks(classes = ""): Directory {
    const selected = classes.split(",").map((name) => name.trim()).filter((name) => name.length > 0);
    return this.dotnetWorkspace()
      .withExec(["dotnet", "run", "-c", "Release", "--project", "benchmarks/Pricing.Benchmarks", "--", "--filter", ...benchmarkFilterOf(selected), "--job", "short", "--exporters", "json", "--artifacts", "/benchmarks"])
      .directory("/benchmarks/results");
  }

  @func()
  benchmarkAllocationBudget(classes = ""): Promise<string> {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace/eng", this.source.directory("eng"))
      .withFile("/workspace/benchmarks/allocation-budget.json", this.source.file("benchmarks/allocation-budget.json"))
      .withDirectory("/workspace/BenchmarkDotNet.Artifacts/results", this.benchmarks(classes))
      .withWorkdir("/workspace")
      .withExec(["node", "eng/benchmarkBudgetCommand.ts", ...(classes.trim() === "" ? [] : ["--selected-only"])])
      .stdout();
  }


  @func()
  codeFormat(): Promise<string> {
    return this.dotnetWorkspace()
      .withExec(["dotnet", "format", "PricingDemo.slnx", "--verify-no-changes", "--no-restore"])
      .withExec(["echo", "dotnet format: whitespace, style, import order and analyzers as committed"])
      .stdout();
  }

  @func()
  codeInspectionReport(files = "*"): File {
    const inspected = inspectedFilesOf(files);
    return this.compiledWorkspace()
      .withExec([
        "dotnet", "jb", "inspectcode", "PricingDemo.slnx", "--no-build", "--properties:Configuration=Release", "--severity=WARNING", "--format=Sarif",
        "--output=/workspace/inspection.sarif", `--exclude=${generatedSources.join(";")}`, ...(inspected ? [`--include=${inspected.join(";")}`] : []),
      ])
      .file("/workspace/inspection.sarif");
  }



  @func()
  async codeInspection(files = "*"): Promise<string> {
    const inspection = this.codeInspectionReport(files);
    keptReports.sarif.push({ name: "inspectcode", file: inspection });
    const report = JSON.parse(await inspection.contents());
    const baseline = JSON.parse(await this.source.file("eng/code-inspection-baseline.json").contents());
    const verdict = verdictOf(baseline, findingsByFile(report), inspectedFilesOf(files));
    if (!verdict.passed) {
      throw new Error(verdict.lines.join("\n"));
    }
    return verdict.lines.join("\n");
  }



  @func()
  openApiDocuments(): Directory {
    return this.compiledWorkspace().directory("/workspace/api");
  }

  @func()
  openApiLint(): Promise<string> {
    return dag
      .container()
      .from(spectralImage)
      .withDirectory("/api", this.openApiDocuments())
      .withFile("/api/.spectral.yaml", this.source.file("api/.spectral.yaml"))
      .withWorkdir("/api")
      .withExec(["spectral", "lint", "--fail-severity", "warn", "--ruleset", ".spectral.yaml", ...apiDocuments])
      .stdout();
  }

  @func()
  async openApiBreakingChanges(baseline: Directory): Promise<string> {
    const current = this.openApiDocuments();
    let checker = dag.container().from(oasdiffImage).withDirectory("/baseline", baseline).withDirectory("/current", current);
    const publishedDocuments = new Set(await baseline.entries());
    for (const document of apiDocuments.filter((candidate) => publishedDocuments.has(candidate))) {
      checker = checker.withExec(["oasdiff", "breaking", `/baseline/${document}`, `/current/${document}`, "--fail-on", "ERR"]);
    }
    return checker.stdout();
  }

  @func()
  protoLint(): Promise<string> {
    return dag.container().from(bufImage).withDirectory("/workspace", this.source).withWorkdir("/workspace").withExec(["buf", "lint"]).withExec(["buf", "format", "--diff", "--exit-code"]).stdout();
  }

  @func()
  protoBreakingChanges(baseline: Directory): Promise<string> {
    return dag
      .container()
      .from(bufImage)
      .withDirectory("/workspace", this.source)
      .withDirectory("/baseline", baseline)
      .withWorkdir("/workspace")
      .withExec(["buf", "breaking", "--against", "/baseline"])
      .stdout();
  }

  @func()
  helmLint(): Promise<string> {
    const chart = this.source.directory("deploy/helm/pricing-platform");
    const helm = this.chartWithDependencies(chart).withExec(["helm", "lint", "--strict", "."]);
    const renderings = [
      ["helm", "template", "pricing", ".", "--output-dir", "/rendered/nats"],
      ["helm", "template", "pricing", ".", "--set", "messaging.transport=Redpanda", "--set", "brokers.nats=false", "--set", "brokers.redpanda=true", "--output-dir", "/rendered/redpanda"],
      ["helm", "template", "pricing", ".", "--set", "messaging.transport=Dapr", "--set", "brokers.nats=false", "--set", "brokers.redpanda=true", "--set", "supplyChain.requireSignedImages=true", "--output-dir", "/rendered/dapr"],
    ];
    const rendered = renderings.reduce((container, command) => container.withExec(command), helm).directory("/rendered");
    return dag
      .container()
      .from(kubeconformImage)
      .withDirectory("/rendered", rendered)
      .withExec(["/kubeconform", "-strict", "-summary", "-ignore-missing-schemas", "-kubernetes-version", "1.34.0", "/rendered"])
      .stdout();
  }

  @func()
  deploymentChecks(): Promise<string> {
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
      .withDirectory("/workspace/deploy", this.source.directory("deploy"))
      .withDirectory("/workspace/eng", this.engWithDependencies())
      .withWorkdir("/workspace")
      .withExec(["node", "eng/verifyDeploymentCommand.ts"])
      .stdout();
  }

  @func()
  serviceObjectiveRules(): Promise<string> {
    return dag
      .container()
      .from(prometheusImage)
      .withDirectory("/deploy/helm/pricing-platform/files/alerts", this.source.directory("deploy/helm/pricing-platform/files/alerts"))
      .withDirectory("/deploy/observability/tests", this.source.directory("deploy/observability/tests"))
      .withWorkdir("/deploy/observability/tests")
      .withEntrypoint([])
      .withExec(["promtool", "check", "rules", "/deploy/helm/pricing-platform/files/alerts/service-objectives.yaml"])
      .withExec(["promtool", "test", "rules", "service-objectives_test.yaml"])
      .stdout();
  }

  @func()
  helmUnitTests(): Promise<string> {
    return dag
      .container()
      .from(helmUnitTestImage)
      .withDirectory("/apps", this.chartWithDependencies(this.source.directory("deploy/helm/pricing-platform")).directory("/chart"), { owner: "1000:1000" })
      .withWorkdir("/apps")
      .withExec(["helm", "unittest", "--strict", "-f", "tests/*_test.yaml", "."])
      .stdout();
  }

  @func()
  async azureChartsChecks(): Promise<string> {
    const placed = ["environment=staging", "location=francecentral", "nameSuffix=abc12"];
    const identifier = "00000000-0000-0000-0000-000000000000";
    const checked = await Promise.all([
      this.azureChartChecks("azure-cluster", [...placed, "kubernetesVersion=v1.34.0", "apiServerAuthorizedRanges={203.0.113.10/32}", "premisesLink.enabled=true"]),
      this.azureChartChecks("azure-foundations", [...placed, `subscriptionId=${identifier}`, `tenantId=${identifier}`, "clusterOidcIssuer=https://issuer.example.com/", "frontDoor.enabled=true", "frontDoor.hosts.desk=pricing.example.com"]),
      this.azureChartChecks("azure-monitoring", [...placed, `subscriptionId=${identifier}`, "clusterOidcIssuer=https://issuer.example.com/"]),
    ]);
    return checked.join("\n");
  }

  private async azureChartChecks(name: string, values: string[]): Promise<string> {
    const chart = this.source.directory(`deploy/helm/${name}`);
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
      .withDirectory("/rendered", rendered)
      .withExec(["/kubeconform", "-strict", "-summary", "-ignore-missing-schemas", "-schema-location", "default", "-schema-location", customResourceSchemas, "/rendered"])
      .stdout();
    const unitTests = dag
      .container()
      .from(helmUnitTestImage)
      .withDirectory("/apps", chart, { owner: "1000:1000" })
      .withWorkdir("/apps")
      .withExec(["helm", "unittest", "--strict", "-f", "tests/*_test.yaml", "."])
      .stdout();
    return (await Promise.all([schemas, unitTests])).join("\n");
  }

  @func()
  managedDatabaseRoles(): Promise<string> {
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
      .withFile("/roles.sql", this.source.file("deploy/helm/pricing-platform/files/managed-database-roles.sql"))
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

  @func()
  async helmInstallTest(): Promise<string> {
    return (await this.installedPlatform("pricing-install-test")).installed.stdout();
  }

  @func()
  async simulatedPlatformEndToEndTests(ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
    const { installed, images } = await this.installedPlatform("pricing-simulated-platform", ciImages, ciImagesUsername, ciImagesToken);
    const kubectl = installed.file("/usr/local/bin/kubectl");
    const kubeconfig = installed.file("/root/.kube/config");
    const deskNode = dag.container().from(deskNodeOnDebianImage);
    const tested = await dag
      .container()
      .from(playwrightImage)
      .withDirectory("/usr/local/lib/node_modules/npm", deskNode.directory("/usr/local/lib/node_modules/npm"))
      .withFile("/usr/local/bin/node", deskNode.file("/usr/local/bin/node"))
      .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npm-cli.js", "/usr/local/bin/npm"])
      .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npx-cli.js", "/usr/local/bin/npx"])
      .withFile("/usr/local/bin/kubectl", kubectl, { permissions: 0o755 })
      .withFile("/root/.kube/config", kubeconfig)
      .withEnvVariable("KUBECONFIG", "/root/.kube/config")
      .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
      .withDirectory("/web", this.source.directory("web"), { exclude: ["node_modules", "dist"] })
      .withWorkdir("/web")
      .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict"])
      .withEnvVariable("DESK_URL", `https://${simulatedPlatformHost}`)
      .withEnvVariable("CLIENT_SITE_URL", `https://client.${simulatedPlatformHost}`)
      .withEnvVariable("CI", "true")
      .withExec([
        "sh",
        "-c",
        [
          "set -e",
          "edge=$(kubectl -n envoy-gateway-system get service -l gateway.envoyproxy.io/owning-gateway-name -o jsonpath='{.items[0].metadata.name}')",
          "kubectl -n envoy-gateway-system port-forward service/$edge 443:443 >/tmp/edge.log 2>&1 &",
          "attempts=0",
          "until node -e \"require('net').connect(443, '127.0.0.1').on('connect', () => process.exit(0)).on('error', () => process.exit(1))\"; do attempts=$((attempts + 1)); if [ $attempts -ge 90 ]; then cat /tmp/edge.log; exit 1; fi; sleep 1; done",
          smokeTestsWithPlatformReport(
            "npx playwright test --project chromium --grep @calibration --retries 0 --reporter list && npx playwright test --project chromium --grep @smoke --repeat-each 2 --retries 0 --reporter list",
          ),
        ].join("\n"),
      ])
      .stdout();
    return `${images}\n${tested}`;
  }

  private async installedPlatform(
    clusterName: string,
    ciImages = "",
    ciImagesUsername = "",
    ciImagesToken?: Secret,
  ): Promise<{ installed: Container; images: string }> {
    const registry = await dag.container().from(registryImage).withExposedPort(5000).asService({ useEntrypoint: true }).start();
    const images = await this.pushedPlatformImages(registry, ciImages, ciImagesUsername, ciImagesToken);
    const registries = dag.directory().withNewFile("registries.yaml", k3sRegistries()).file("registries.yaml");
    const k3s = dag.k3S(clusterName, { image: k3sImage });
    const serverContainer = k3s.container().withServiceBinding("registry", registry).withMountedFile("/etc/rancher/k3s/registries.yaml", registries);
    const cluster = k3s.withContainer(serverContainer);
    await serverContainer.asService({ args: ["sh", "-c", k3sServerCommand], insecureRootCapabilities: true, useEntrypoint: true }).start();
    const installed = await dag
      .container()
      .from(helmfileImage)
      .withFile("/root/.kube/config", cluster.config())
      .withEnvVariable("KUBECONFIG", "/root/.kube/config")
      .withDirectory("/deploy", this.source.directory("deploy"))
      .withWorkdir("/deploy")
      .withExec([
        "sh",
        "-c",
        installedWithPodReports([
          "helmfile",
          "--environment",
          "local",
          "--state-values-set",
          `imageRegistry=${platformImageRegistry}`,
          "--state-values-set",
          "imagePullPolicy=IfNotPresent",
          "--state-values-set",
          "logsAndTraces=false",
          "--state-values-set",
          "chaosExperiments=false",
          "--state-values-set",
          "traderAbsenceTimeout=00:00:00",
          "--state-values-set",
          "simulatedMarket=true",
          "apply",
          "--skip-diff-on-install",
        ]),
      ])
      .withExec(["sh", "-c", referenceDataReconciledOnce()])
      .withExec(["helm", "test", "pricing-platform", "--namespace", "pricing", "--timeout", "5m", "--logs"])
      .sync();
    return { installed, images };
  }

  private async pushedPlatformImages(registry: Service, ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
    const references = ciImageReferencesOf(ciImages);
    const reused: string[] = [];
    const built: string[] = [];
    await Promise.all(
      this.platformImages().map(async ({ image, name }) => {
        const previous = await previouslyBuiltImage(references.get(name), ciImagesUsername, ciImagesToken);
        (previous ? reused : built).push(name);
        await dag
          .container()
          .from(craneImage)
          .withServiceBinding("registry", registry)
          .withFile(`/images/${name}.tar`, (previous ?? image).asTarball(), { permissions: 0o644 })
          .withExec(["crane", "push", `/images/${name}.tar`, platformImageReference(name, simulatedPlatformImageTag), "--insecure"])
          .sync();
      }),
    );
    return reuseSummaryOf(reused, built);
  }

  @func()
  async publishCiImages(ciImages: string, username: string, token: Secret): Promise<string> {
    const references = ciImageReferencesOf(ciImages);
    const published = await Promise.all(
      this.platformImages()
        .filter(({ name }) => references.has(name))
        .map(async ({ image, name }) => {
          const reference = references.get(name) ?? "";
          if (await previouslyBuiltImage(reference, username, token)) {
            return `${name}: already published`;
          }
          return `${name}: ${await image.withRegistryAuth(registryOfReference(reference), username, token).publish(reference)}`;
        }),
    );
    return published.join("\n");
  }

  @func()
  async publishHelmCharts(
    registry: string,
    username: string,
    password: Secret,
    version: string,
    identityToken: Secret,
  ): Promise<string> {
    const chartsRepository = `oci://${registry}/pricing-charts`;
    await dag
      .container()
      .from(helmImage)
      .withSecretVariable("REGISTRY_PASSWORD", password)
      .withDirectory("/charts", this.source.directory("deploy/helm"))
      .withWorkdir("/charts")
      .withExec(["sh", "-c", `printenv REGISTRY_PASSWORD | helm registry login ${registryHostOf(registry)} -u ${username} --password-stdin`])
      .withExec(["helm", "dependency", "build", "pricing-platform"])
      .withExec(["helm", "package", "pricing-platform", "--version", version, "--app-version", version, "--destination", "/packages"])
      .withExec(["helm", "package", "cluster-baseline", "--version", version, "--destination", "/packages"])
      .withExec(["helm", "push", `/packages/pricing-platform-${version}.tgz`, chartsRepository])
      .withExec(["helm", "push", `/packages/cluster-baseline-${version}.tgz`, chartsRepository])
      .sync();
    return dag
      .container()
      .from(cosignImage)
      .withSecretVariable("SIGSTORE_ID_TOKEN", identityToken)
      .withSecretVariable("REGISTRY_PASSWORD", password)
      .withExec(["sh", "-c", `cosign login ${registryHostOf(registry)} -u ${username} -p "$REGISTRY_PASSWORD"`])
      .withExec(["cosign", "sign", "--yes", `${registry}/pricing-charts/pricing-platform:${version}`])
      .withExec(["cosign", "sign", "--yes", `${registry}/pricing-charts/cluster-baseline:${version}`])
      .stdout();
  }

  @func()
  async release(
    registry: string,
    username: string,
    password: Secret,
    version: string,
    identityToken: Secret,
    dockerSocket: Socket,
    testcontainersHost = "host.docker.internal",
    invocationId = "local",
    checked = false,
  ): Promise<string[]> {
    if (!checked) {
      await this.checks(dockerSocket, testcontainersHost);
    }
    await this.helmInstallTest();
    this.buildsARelease = true;
    const images = await this.publishSignedImages(registry, username, password, version, identityToken, invocationId);
    await this.publishHelmCharts(registry, username, password, version, identityToken);
    return images;
  }

  @func()
  deskBuild(): Container {
    return this.webWorkspace().withEnvVariable("DESK_RELEASE", this.buildsARelease ? "true" : "false").withExec(["npm", "run", "build"]);
  }

  private deskTested(): Promise<Container> {
    deskTestedOnce ??= this.deskTestedRerunningFailures();
    return deskTestedOnce;
  }

  private async deskTestedRerunningFailures(): Promise<Container> {
    const tested = this.webWorkspace().withExec(
      ["npm", "test", "--", "--reporter=default", "--reporter=junit", "--outputFile.junit=/web/test-reports/desk.xml", "--reporter=json", "--outputFile.json=/web/test-reports/desk.json"],
      { expect: ReturnType.Any },
    );
    if ((await tested.exitCode()) === 0) {
      return tested;
    }
    const failed = failedDeskTestsOf(await tested.file("/web/test-reports/desk.json").contents().catch(() => ""));
    const files = deskFilesToRerun(failed);
    if (files.length > 0) {
      const rerun = tested.withExec(["npx", "vitest", "run", ...files, "--reporter=default"], { expect: ReturnType.Any });
      if ((await rerun.exitCode()) === 0) {
        const flaky = { name: "desk", tests: failed.map((test) => `${test.file} > ${test.test}`) };
        keptReports.flaky.push(flaky);
        console.log(flakyLogLines([flaky]).join("\n"));
        const flakyList = flaky.tests.map((test) => "- " + test).join("\n");
        throw new Error(`desk has flaky tests (failed, then passed when their files were rerun):\n${flakyList}`);
      }
    }
    throw new Error(`desk tests failed:\n${lastLines(await tested.stdout(), 60)}`);
  }

  @func()
  async webChecks(): Promise<string> {
    const workspace = this.webWorkspace();
    const outcomes = await Promise.all([
      workspace.withExec(["npm", "run", "lint"]).withExec(["npm", "run", "knip"]).stdout(),
      this.deskTested().then((tested) => tested.stdout()),
      this.deskBuild().withExec(["npm", "run", "bundle:budget"]).withExec(["npm", "run", "bundle:client-leaks"]).stdout(),
      this.deskStoryReferences(),
      this.deskInRealBrowsers(),
    ]);
    return outcomes.join("\n");
  }

  @func()
  async deskInRealBrowsers(): Promise<string> {
    const tested = this.deskWithBrowsers().withExec(["npm", "run", "test:browser"], { expect: ReturnType.Any });
    const output = await tested.stdout();
    if ((await tested.exitCode()) !== 0) {
      throw new Error(`desk tests in real browsers failed:\n${lastLines(output, 60)}`);
    }
    return output;
  }

  private deskWithBrowsers(): Container {
    const deskNode = dag.container().from(deskNodeOnDebianImage);
    return dag
      .container()
      .from(playwrightImage)
      .withDirectory("/usr/local/lib/node_modules/npm", deskNode.directory("/usr/local/lib/node_modules/npm"))
      .withFile("/usr/local/bin/node", deskNode.file("/usr/local/bin/node"))
      .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npm-cli.js", "/usr/local/bin/npm"])
      .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npx-cli.js", "/usr/local/bin/npx"])
      .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
      .withDirectory("/web", this.source.directory("web"), { exclude: ["node_modules", "dist", "storybook-static", "test-results"] })
      .withWorkdir("/web")
      .withExec(deskPackagesInstalled);
  }

  @func()
  async deskStoryReferences(): Promise<string> {
    const photographed = this.deskWithBrowsers()
      .withExec(["npm", "run", "build-storybook"])
      .withExec(["sh", "-c", "mkdir -p stories-visual/references && ls stories-visual/references > /web/references-before.txt"])
      .withExec(["npx", "playwright", "test", "-c", "playwright.stories.config.ts", "--update-snapshots=missing"], { expect: ReturnType.Any });
    const exitCode = await photographed.exitCode();
    const output = (await photographed.stdout()).slice(-4000);
    const before = (await photographed.file("/web/references-before.txt").contents()).split("\n").filter((name) => name.length > 0);
    const verdict = storyReferencesVerdict(before, await photographed.directory("/web/stories-visual/references").entries(), exitCode, output);
    if (verdict.written.length > 0) {
      writtenStoryReferences = photographed.directory("/web/stories-visual/references");
    }
    if (exitCode !== 0) {
      storyReferenceDifferences = photographed.directory("/web/test-results");
    }
    if (!verdict.passed) {
      throw new Error(verdict.message);
    }
    return verdict.message;
  }

  @func()
  webMutationTests(baseline?: Directory, mutatedFiles = "*"): Directory {
    return this.webMutationRun(baseline, mutatedFiles, ReturnType.Success).directory("/web/reports");
  }

  private webMutationRun(baseline: Directory | undefined, mutatedFiles: string, expect: ReturnType): Container {
    const workspace = baseline
      ? this.webWorkspace().withDirectory("/web/reports", baseline, { include: ["stryker-incremental.json"] })
      : this.webWorkspace();
    const onlyChangedFiles = mutatedFiles === "*" ? [] : ["--mutate", mutatedFiles, "--ignoreStatic"];
    return workspace.withExec(["npm", "run", "test:mutation", "--", "--concurrency", `${parallelTestProcesses}`, ...onlyChangedFiles], { expect });
  }

  @func()
  chiseledBaseImage(target: string, platform?: Platform, archiveDay = new Date().toISOString().slice(0, 10)): Container {
    return this.source.directory("deploy/base-images").dockerBuild({
      target,
      ...(platform ? { platform } : {}),
      buildArgs: [
        { name: "UBUNTU_ARCHIVE_STATE", value: archiveDay },
        { name: "ASPNET_VERSION", value: chiseledAspnetVersion },
      ],
    });
  }

  @func()
  serviceImages(): Container[] {
    return containerizedServices.map((service) => {
      const platform = service.nativeAot ? undefined : ("linux/amd64" as Platform);
      const published = dag
        .container(platform ? { platform } : {})
        .import_(
          (service.nativeAot ? this.dotnetWorkspace(nativeAotSdkImage) : this.dotnetWorkspace())
            .withExec([
              "dotnet", "publish", service.project, "-c", "Release", ...(service.nativeAot ? [] : ["-r", "linux-x64", "--self-contained", "false"]), "-t:PublishContainer",
              `-p:ContainerArchiveOutputPath=/images/${service.image}.tar`, `-p:ContainerRepository=${service.image}`, "-p:OpenApiGenerateDocuments=false",
            ])
            .file(`/images/${service.image}.tar`),
        );
      const base = service.nativeAot ? "runtime-deps" : "aspnet-composite";
      const rebased = published
        .withRootfs(this.chiseledBaseImage(base, platform).rootfs().withDirectory("/app", published.directory("/app")))
        .withLabel("org.opencontainers.image.base.name", `pricing/chiseled-${base}:${chiseledAspnetVersion}`)
        .withoutLabel("org.opencontainers.image.base.digest");
      return service.nativeAot
        ? rebased
        : rebased.withEnvVariable("DOTNET_VERSION", chiseledAspnetVersion).withEnvVariable("ASPNET_VERSION", chiseledAspnetVersion);
    });
  }

  @func()
  async reproducibleServiceBuilds(): Promise<string> {
    const publishedApplication = (service: (typeof containerizedServices)[number], build: number) =>
      (service.nativeAot ? this.dotnetWorkspace(nativeAotSdkImage) : this.dotnetWorkspace())
        .withEnvVariable("PRICING_REPRODUCIBILITY_BUILD", `${build}`)
        .withExec([
          "dotnet", "publish", service.project, "-c", "Release", ...(service.nativeAot ? [] : ["-r", "linux-x64", "--self-contained", "false"]),
          "-p:OpenApiGenerateDocuments=false", "-o", "/published",
        ])
        .directory("/published");
    const builds = await Promise.all(
      containerizedServices.map(async (service) => ({
        name: service.image,
        digests: await Promise.all([publishedApplication(service, 1).digest(), publishedApplication(service, 2).digest()]),
      })),
    );
    const verdict = reproducibilityVerdict(builds);
    if (!verdict.passed) {
      throw new Error(verdict.report);
    }
    return verdict.report;
  }

  @func()
  webImage(): Container {
    const site = this.deskBuild().directory("/web/dist");
    return dag
      .container()
      .from(nginxImage)
      .withUser("root")
      .withExec(["apk", "upgrade", "--no-cache"])
      .withUser("101")
      .withDirectory("/usr/share/nginx/html", site)
      .withFile("/etc/nginx/conf.d/default.conf", this.source.file("web/nginx.conf"))
      .withExposedPort(8080);
  }

  @func()
  async deskChecks(baseline: Directory, mutates = true, mutatedFiles = "*"): Promise<Directory> {
    let reports = dag.directory();
    let passed = true;
    let detail = "";
    try {
      const checked = await this.deskCheckedReports(baseline, mutates, mutatedFiles);
      reports = checked.reports;
      if (checked.mutationFailure) {
        passed = false;
        detail = checked.mutationFailure;
      }
    } catch (deskError) {
      passed = false;
      detail = deskError instanceof Error ? deskError.message : String(deskError);
      const testReports = await this.deskTested()
        .then((tested) => tested.directory("/web/test-reports").sync())
        .catch(() => undefined);
      if (testReports) {
        reports = reports.withDirectory("desk-tests", testReports);
      }
    }
    if (writtenStoryReferences) {
      reports = reports.withDirectory("story-references", writtenStoryReferences);
    }
    if (storyReferenceDifferences) {
      reports = reports.withDirectory("story-differences", storyReferenceDifferences);
    }
    return reports.withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary("desk", passed, detail, []));
  }

  private async deskCheckedReports(baseline: Directory, mutates: boolean, mutatedFiles: string): Promise<{ reports: Directory; mutationFailure?: string }> {
    const checked = Promise.all([this.webChecks(), this.webSecurityHeaders()]);
    checked.catch(() => undefined);
    const testReports = dag.directory().withDirectory("desk-tests", (await this.deskTested()).directory("/web/test-reports"));
    if (!mutates) {
      await checked;
      return { reports: testReports };
    }
    const mutation = this.webMutationRun(baseline, mutatedFiles, ReturnType.Any);
    const [, exitCode] = await Promise.all([checked, mutation.exitCode()]);
    const reports = mutation.directory("/web/reports").withDirectory("desk-tests", testReports.directory("desk-tests"));
    return exitCode === 0 ? { reports } : { reports, mutationFailure: mutationFailureOf(await mutation.stdout()) };
  }

  @func()
  webSecurityHeaders(): Promise<string> {
    return dag
      .container()
      .from(nodeImage)
      .withServiceBinding("desk", this.webImage().asService({ useEntrypoint: true }))
      .withFile("/check-security-headers.mjs", this.source.file("web/scripts/check-security-headers.mjs"))
      .withExec(["node", "/check-security-headers.mjs", "http://desk:8080"])
      .stdout();
  }

  @func()
  deskLoad(deskUrl: string, traders = 50, holdSeconds = 120, rampSeconds = 60): Promise<string> {
    return dag
      .container()
      .from(k6Image)
      .withDirectory("/load", this.source.directory("web/load"))
      .withEnvVariable("DESK_URL", deskUrl)
      .withEnvVariable("TRADERS", String(traders))
      .withEnvVariable("HOLD_SECONDS", String(holdSeconds))
      .withEnvVariable("RAMP_SECONDS", String(rampSeconds))
      .withExec(["k6", "run", "--quiet", "/load/deskTraders.ts"])
      .stdout();
  }

  @func()
  keycloakImage(): Container {
    return this.source.directory("deploy/keycloak").dockerBuild();
  }

  @func()
  marketHistoryDatabaseImage(): Container {
    return this.source.directory("deploy/postgres-market-history").dockerBuild();
  }

  @func()
  dotnetProfilerImage(): Container {
    return this.source.directory("deploy/profiling").dockerBuild();
  }

  private platformImages(): { image: Container; name: string }[] {
    return [
      ...this.serviceImages().map((image, index) => ({ image, name: containerizedServices[index]?.image ?? "unknown" })),
      { image: this.webImage(), name: "web" },
      { image: this.keycloakImage(), name: "keycloak" },
      { image: this.marketHistoryDatabaseImage(), name: "postgres-market-history" },
      { image: this.dotnetProfilerImage(), name: "dotnet-profiler" },
    ];
  }

  @func()
  async scanImages(): Promise<string> {
    const vulnerabilityDatabases = this.vulnerabilityDatabases();
    const scan = ["trivy", "image", "--input", "/image.tar", "--cache-dir", "/trivy", "--skip-db-update", "--skip-java-db-update", "--severity", "HIGH,CRITICAL", "--ignore-unfixed"];
    const reports = await Promise.all(
      this.platformImages().map(({ image, name }) => {
        const scanner = dag.container().from(trivyImage).withDirectory("/trivy", vulnerabilityDatabases).withFile("/image.tar", image.asTarball());
        return this.scannedWithFindings(
          `trivy-${name}`,
          scanner.withExec([...scan, "--format", "sarif", "--output", "/image.sarif"]),
          [...scan, "--exit-code", "1"],
          "/image.sarif",
        );
      }),
    );
    return reports.join("\n");
  }

  @func()
  async serviceImagesStart(): Promise<string> {
    const images = this.serviceImages();
    const checks = await Promise.all(
      containerizedServices.map(async (service, index) => {
        const packages = await images[index].file("/var/lib/dpkg/status").contents();
        if (!/^Package: libc6$/m.test(packages)) {
          throw new Error(`${service.image} declares no libc6 in /var/lib/dpkg/status: an image scan would see no package and pass for nothing.`);
        }
        if (service.nativeAot) {
          await images[index].file(`/app/${service.project.split("/").pop()}`).size();
          return `${service.image}: native executable on runtime-deps`;
        }
        const runtimes = await images[index].withExec(["/usr/bin/dotnet", "--list-runtimes"]).stdout();
        if (!runtimes.includes(`Microsoft.AspNetCore.App ${chiseledAspnetVersion}`)) {
          throw new Error(`${service.image} does not run ASP.NET Core ${chiseledAspnetVersion} on the chiseled base:\n${runtimes}`);
        }
        return `${service.image}: ASP.NET Core ${chiseledAspnetVersion} starts on the chiseled base`;
      }),
    );
    return checks.join("\n");
  }

  @func()
  async buildImages(): Promise<string> {
    const images = this.platformImages();
    await Promise.all(images.map(({ image }) => image.sync()));
    return `${images.length} images built`;
  }

  @func()
  publish(registry: string, username: string, password: Secret, tag: string): Promise<string[]> {
    const images = this.platformImages();
    return Promise.all(
      images.map(({ image, name }) => image.withRegistryAuth(registry, username, password).publish(`${registry}/${name}:${tag}`)),
    );
  }

  @func()
  async dependencyAudit(): Promise<string> {
    const dotnetAudit = this.dotnetWorkspace()
      .withEnvVariable("NuGetAudit", "true")
      .withExec(["dotnet", "restore", "PricingDemo.slnx", "--locked-mode", "-p:ContinuousIntegrationBuild=true"])
      .withExec(["sh", "-c", "dotnet list PricingDemo.slnx package --vulnerable --include-transitive | tee /audit.txt && ! grep -q 'has the following vulnerable packages' /audit.txt"])
      .stdout();
    const webAudit = this.webWorkspace().withExec(["npm", "audit", "signatures"]).withExec(["npm", "audit", "--omit=dev", "--audit-level=moderate"]).withExec(["npm", "audit", "--audit-level=high"]).stdout();
    const lockfileScan = dag
      .container()
      .from(osvScannerImage)
      .withDirectory("/workspace", this.source)
      .withExec(["/osv-scanner", "scan", "source", "--recursive", "/workspace"])
      .stdout();
    const siteAudit = this.siteWorkspace().withExec(["npm", "audit", "signatures"]).withExec(["npm", "audit", "--audit-level=moderate"]).stdout();
    return (await Promise.all([dotnetAudit, webAudit, siteAudit, lockfileScan])).join("\n");
  }

  private async scannedWithFindings(name: string, scanner: Container, scan: string[], sarifPath: string): Promise<string> {
    const scanned = scanner.withExec(scan, { expect: ReturnType.Any });
    const exitCode = await scanned.exitCode();
    keptReports.sarif.push({ name, file: scanned.file(sarifPath) });
    const output = await scanned.stdout();
    if (exitCode !== 0) {
      throw new Error(`${name} found what it must refuse (exit code ${exitCode}):\n${lastLines(output + (await scanned.stderr()), 80)}`);
    }
    return output;
  }

  @func()
  secretScan(): Promise<string> {
    const scanner = dag.container().from(gitleaksImage).withDirectory("/workspace", this.source);
    return this.scannedWithFindings(
      "gitleaks",
      scanner,
      ["gitleaks", "dir", "/workspace", "--redact", "--no-banner", "--exit-code", "1", "--report-format", "sarif", "--report-path", "/gitleaks.sarif"],
      "/gitleaks.sarif",
    );
  }

  @func()
  staticAnalysis(): Promise<string> {
    const scanner = dag.container().from(semgrepImage).withDirectory("/src", this.source).withWorkdir("/src");
    return this.scannedWithFindings(
      "semgrep",
      scanner,
      ["semgrep", "scan", "--config", "p/csharp", "--config", "p/typescript", "--config", "p/kubernetes", "--config", "p/secrets", "--error", "--metrics", "off", "--sarif-output=/semgrep.sarif"],
      "/semgrep.sarif",
    );
  }

  @func()
  kubernetesConfigScan(): Promise<string> {
    const rendered = this.chartWithDependencies(this.source.directory("deploy/helm/pricing-platform"))
      .withExec(["helm", "template", "pricing", ".", "--set", "supplyChain.requireSignedImages=true", "--output-dir", "/rendered"])
      .directory("/rendered/pricing-platform/templates");
    const scanner = dag.container().from(trivyImage).withDirectory("/rendered", rendered);
    const scan = ["trivy", "config", "--severity", "HIGH,CRITICAL", "/rendered"];
    return this.scannedWithFindings(
      "trivy-kubernetes",
      scanner.withExec([...scan, "--format", "sarif", "--output", "/trivy-config.sarif"]),
      [...scan, "--exit-code", "1"],
      "/trivy-config.sarif",
    );
  }

  @func()
  softwareBillsOfMaterials(): Directory {
    const images = this.platformImages();
    let sbomGenerator = dag.container().from(syftImage);
    for (const { image, name } of images) {
      sbomGenerator = sbomGenerator
        .withFile(`/images/${name}.tar`, image.asTarball())
        .withExec(["/syft", "scan", `docker-archive:/images/${name}.tar`, "--output", `cyclonedx-json=/sbom/${name}.cdx.json`]);
    }
    return sbomGenerator.directory("/sbom");
  }

  @func()
  async provenancePredicates(registry: string, tag: string, invocationId = "local"): Promise<Directory> {
    const startedOn = new Date().toISOString();
    const images = this.platformImages();
    const described = await Promise.all(
      images.map(async ({ image, name }) => ({
        name,
        baseImage: name === "web" ? nginxImage : ((await image.label("org.opencontainers.image.base.name")) ?? ""),
        baseDigest: name === "web" ? "" : ((await image.label("org.opencontainers.image.base.digest")) ?? ""),
      })),
    );
    const sourceDigest = await this.source.digest();
    const predicates = await dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace/eng", this.source.directory("eng"))
      .withWorkdir("/workspace")
      .withExec([
        "node", "eng/slsaProvenanceCommand.ts", JSON.stringify(described),
        "--registry", registry, "--tag", tag, "--source-digest", sourceDigest, "--invocation-id", invocationId,
        "--started-on", startedOn, "--finished-on", new Date().toISOString(),
      ])
      .stdout();
    return filesOfEachImage(predicates, "provenance");
  }

  private vulnerabilityDatabases(): Directory {
    return dag
      .container()
      .from(trivyImage)
      .withExec(["trivy", "image", "--download-db-only", "--cache-dir", "/trivy"])
      .withExec(["trivy", "image", "--download-java-db-only", "--cache-dir", "/trivy"])
      .directory("/trivy");
  }

  @func()
  vulnerabilityReports(): Directory {
    const databases = this.vulnerabilityDatabases();
    let reports = dag.directory();
    for (const { image, name } of this.platformImages()) {
      reports = reports.withFile(
        `${name}.json`,
        dag
          .container()
          .from(trivyImage)
          .withDirectory("/trivy", databases)
          .withFile("/image.tar", image.asTarball())
          .withExec([
            "trivy", "image", "--input", "/image.tar", "--cache-dir", "/trivy", "--skip-db-update", "--skip-java-db-update",
            "--format", "json", "--output", "/report.json",
          ])
          .file("/report.json"),
      );
    }
    return reports;
  }

  @func()
  async vexDocuments(references: string[], timestamp: string): Promise<Directory> {
    const referencesByImage = Object.fromEntries(this.platformImages().map(({ name }, index) => [name, references[index] ?? ""]));
    const documents = await dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace/eng", this.source.directory("eng"))
      .withFile("/workspace/deploy/vex/assessments.json", this.source.file("deploy/vex/assessments.json"))
      .withDirectory("/workspace/vex-reports", this.vulnerabilityReports())
      .withWorkdir("/workspace")
      .withExec(["node", "eng/openVexCommand.ts", JSON.stringify(referencesByImage), "--timestamp", timestamp])
      .stdout();
    return filesOfEachImage(documents, "openvex");
  }

  private engWithDependencies(): Directory {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/eng", this.source.directory("eng"), { include: ["*.ts", "test/**", "package.json", "package-lock.json", ".npmrc"] })
      .withWorkdir("/eng")
      .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict", "--no-audit"])
      .withExec(["npm", "audit", "signatures"])
      .directory("/eng");
  }

  private engWorkspace(): Container {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace/eng", this.engWithDependencies())
      .withDirectory("/workspace/deploy", this.source.directory("deploy"))
      .withFile("/workspace/docs/azure-setup.md", this.source.file("docs/azure-setup.md"))
      .withWorkdir("/workspace");
  }

  @func()
  desktopShell(): Promise<string> {
    return dag
      .container()
      .from(rustImage)
      .withMountedCache("/var/cache/apt", dag.cacheVolume("desktop-apt-cache"))
      .withExec([
        "sh",
        "-c",
        "apt-get update && apt-get install -y --no-install-recommends pkg-config libwebkit2gtk-4.1-dev libgtk-3-dev libayatana-appindicator3-dev librsvg2-dev libsoup-3.0-dev",
      ])
      .withMountedCache("/usr/local/cargo/registry", dag.cacheVolume("desktop-cargo-registry"))
      .withMountedCache("/desktop/target", dag.cacheVolume("desktop-cargo-target"))
      .withDirectory("/desktop", this.source.directory("desktop"))
      .withWorkdir("/desktop")
      .withExec(["rustup", "component", "add", "rustfmt", "clippy"])
      .withExec(["cargo", "fmt", "--check"])
      .withExec(["cargo", "clippy", "--all-targets", "--locked", "--", "-D", "warnings"])
      .withExec(["cargo", "test", "--locked"])
      .stdout();
  }

  @func()
  engToolTests(): Promise<string> {
    return this.engWorkspace()
      .withExec(["sh", "-c", "node --test eng/test/*.test.ts"])
      .withExec(["node", "eng/openVexCommand.ts", "--validate"])
      .stdout();
  }

  @func()
  async publishSignedImages(
    registry: string,
    username: string,
    password: Secret,
    tag: string,
    identityToken: Secret,
    invocationId = "local",
  ): Promise<string[]> {
    const publishedReferences = await this.publish(registry, username, password, tag);
    const sboms = this.softwareBillsOfMaterials();
    const provenance = await this.provenancePredicates(registry, tag, invocationId);
    const imageNames = this.platformImages().map(({ name }) => name);
    const vex = await this.vexDocuments(publishedReferences, new Date().toISOString());
    return Promise.all(
      publishedReferences.map((reference, index) =>
        dag
          .container()
          .from(cosignImage)
          .withSecretVariable("SIGSTORE_ID_TOKEN", identityToken)
          .withSecretVariable("REGISTRY_PASSWORD", password)
          .withFile("/sbom.cdx.json", sboms.file(`${imageNames[index]}.cdx.json`))
          .withFile("/provenance.json", provenance.file(`${imageNames[index]}.provenance.json`))
          .withFile("/vex.json", vex.file(`${imageNames[index]}.openvex.json`))
          .withExec(["sh", "-c", `cosign login ${registryHostOf(registry)} -u ${username} -p "$REGISTRY_PASSWORD"`])
          .withExec(["cosign", "sign", "--yes", reference])
          .withExec(["cosign", "attest", "--yes", "--type", "cyclonedx", "--predicate", "/sbom.cdx.json", reference])
          .withExec(["cosign", "attest", "--yes", "--type", "slsaprovenance1", "--predicate", "/provenance.json", reference])
          .withExec(["cosign", "attest", "--yes", "--type", "openvex", "--predicate", "/vex.json", reference])
          .stdout()
          .then(() => reference),
      ),
    );
  }

  @func()
  async checks(dockerSocket: Socket, testcontainersHost = "host.docker.internal", contractBaseline?: Directory): Promise<string> {
    const outcomes = await Promise.all(
      checkGroups
        .filter((group) => group !== "watches")
        .map((group) => this.checkGroup(group, dockerSocket, testcontainersHost, contractBaseline)),
    );
    return outcomes.join("\n");
  }

  @func()
  async checkGroup(
    group: string,
    dockerSocket?: Socket,
    testcontainersHost = "host.docker.internal",
    contractBaseline?: Directory,
    mutatedProjects = "*",
    mutatedFiles = "*",
    inspectsCode = true,
    deskMutation = true,
    auditsDependencies = true,
    qualityToken?: Secret,
    pullRequest = "",
    pullRequestBranch = "",
    pullRequestBase = "",
    branch = "",
    explorationIterations = 300,
    breakingChangeDeclared = false,
    testedProjects = "*",
    benchmarkClasses = "",
    ciImages = "",
    ciImagesUsername = "",
    ciImagesToken?: Secret,
  ): Promise<string> {
    this.auditsPackagesOnRestore = auditsDependencies;
    const checksOf: Record<string, () => Promise<string>[]> = {
      concurrency: () => [this.concurrencyTests(explorationIterations)],
      quality: () => [qualityToken ? this.qualityAnalysis(qualityToken, pullRequest, pullRequestBranch, pullRequestBase, branch, testedProjects) : this.everyTest(testedProjects)],
      benchmarks: () => [this.benchmarkAllocationBudget(benchmarkClasses)],
      "time-travel": () => [this.timeTravelTests()],
      stability: () => [this.stabilityTests(), this.reproducibleServiceBuilds()],
      mutation: () => [
        this.mutationTests(mutatedProjects, mutatedFiles)
          .then((reports) => reports.entries())
          .then((projects) => `mutation score of ${projects.length} projects at least their floor`),
      ],
      desk: () => [
        this.webChecks(),
        this.webSecurityHeaders(),
        ...(deskMutation ? [this.webMutationTests().entries().then(() => "desk mutation score at least 80")] : []),
      ],
      watches: () => [this.dependencyAudit(), this.scanImages(), this.prereleasePackages()],
      images: () => [auditsDependencies ? this.scanImages() : this.buildImages(), this.serviceImagesStart()],
      platform: () => [this.simulatedPlatformEndToEndTests(ciImages, ciImagesUsername, ciImagesToken)],
      deployment: () => [this.kubernetesConfigScan(), this.helmLint(), this.helmUnitTests(), this.azureChartsChecks(), this.managedDatabaseRoles(), this.deploymentChecks(), this.serviceObjectiveRules()],
      contracts: () => [
        this.codeFormat(),
        ...(inspectsCode ? [this.codeInspection(mutatedFiles)] : []),
        this.openApiLint(),
        this.protoLint(),
        ...(contractBaseline
          ? [this.openApiBreakingChanges(contractBaseline.directory("api")), this.protoBreakingChanges(contractBaseline)].map((check) =>
              breakingChangeDeclared ? check.catch((breakingError: unknown) => acceptedBreakingChange(breakingError)) : check,
            )
          : []),
        ...(contractBaseline ? [this.contractingMigrations(contractBaseline)] : []),
      ],
      static: () => [
        this.secretScan(),
        this.staticAnalysis(),
        ...(auditsDependencies ? [this.dependencyAudit()] : []),
        this.engToolTests(),
        this.desktopShell(),
        this.ciModuleTests(),
        this.projectSite(),
        this.workstationToolingScript(),
        this.lineEndings(),
      ],
    };
    const checksOfGroup = checksOf[group];
    if (!checksOfGroup) {
      throw new Error(`Unknown check group ${group}; known groups: ${checkGroups.join(", ")}.`);
    }
    return (await Promise.all(checksOfGroup())).join("\n");
  }

  @func()
  async reportWatches(watchesPassed: boolean, runUrl: string, repository: string, token: Secret): Promise<string> {
    const headers = {
      Authorization: `Bearer ${await token.plaintext()}`,
      Accept: "application/vnd.github+json",
      "User-Agent": "pricing-platform-ci",
    };
    const api = `https://api.github.com/repos/${repository}`;
    const listed = await fetch(`${api}/issues?state=open&per_page=100`, { headers });
    if (!listed.ok) {
      throw new Error(`Listing the open issues of ${repository} answered ${listed.status}.`);
    }
    const requests = watchReportRequests(watchesPassed, openWatchIssueOf((await listed.json()) as OpenIssue[]), runUrl);
    for (const request of requests) {
      const answered = await fetch(`${api}/${request.path}`, { method: request.method, headers, body: JSON.stringify(request.body) });
      if (!answered.ok) {
        throw new Error(`${request.method} ${request.path} answered ${answered.status}.`);
      }
    }
    return requests.length === 0 ? "watches green, no issue open" : requests.map((request) => `${request.method} ${request.path}`).join("\n");
  }

  private ciModuleWorkspace(): Container {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace/ci", this.source.directory("ci"), { include: ["src", "plan", "budget", "test", "mutation-targets.json", "stage-budget.json"] })
      .withFile("/workspace/tests/Concurrency.Tests/rewrite.coyote.json", this.source.file("tests/Concurrency.Tests/rewrite.coyote.json"))
      .withDirectory("/workspace/.github/workflows", this.source.directory(".github/workflows"))
      .withWorkdir("/workspace/ci");
  }

  @func()
  workstationToolingScript(): Promise<string> {
    return dag
      .container()
      .from(shellcheckImage)
      .withFile("/eng/workstation-tooling.sh", this.source.file("eng/workstation-tooling.sh"))
      .withExec(["shellcheck", "--severity=warning", "--shell=bash", "/eng/workstation-tooling.sh"])
      .stdout();
  }

  @func()
  contractingMigrations(baseline: Directory): Promise<string> {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace", this.source, { include: ["src/**/Persistence/Migrations/*.cs"] })
      .withDirectory("/baseline", baseline, { include: ["src/**/Persistence/Migrations/*.cs"] })
      .withFile("/checker/src/contractingMigrations.ts", this.source.file("ci/src/contractingMigrations.ts"))
      .withFile("/checker/cli/contractingMigrations.ts", this.source.file("ci/cli/contractingMigrations.ts"))
      .withExec(["node", "/checker/cli/contractingMigrations.ts"])
      .stdout();
  }

  @func()
  lineEndings(): Promise<string> {
    return dag
      .container()
      .from(nodeImage)
      .withDirectory("/workspace", this.source)
      .withFile("/checker/src/lineEndings.ts", this.source.file("ci/src/lineEndings.ts"))
      .withFile("/checker/cli/lineEndings.ts", this.source.file("ci/cli/lineEndings.ts"))
      .withExec(["node", "/checker/cli/lineEndings.ts"])
      .stdout();
  }

  @func()
  async prereleasePackages(): Promise<string> {
    const dependencies = prereleasePackagesOf(await this.source.file("Directory.Packages.props").contents());
    const released = await Promise.all(
      dependencies.map(async (dependency) => {
        const answer = await fetch(`https://api.nuget.org/v3-flatcontainer/${dependency.id.toLowerCase()}/index.json`, {
          headers: { "User-Agent": "pricing-platform-ci" },
        });
        if (!answer.ok) {
          throw new Error(`NuGet answered ${answer.status} for ${dependency.id}.`);
        }
        const { versions } = (await answer.json()) as { versions: string[] };
        return { dependency, stable: stableReleaseOf(dependency, versions) };
      }),
    );
    const verdict = prereleaseVerdict(released);
    if (!verdict.passed) {
      throw new Error(verdict.report);
    }
    return verdict.report;
  }

  @func()
  ciModuleTests(): Promise<string> {
    return this.ciModuleWorkspace().withExec(["sh", "-c", "node --test test/*.test.ts"]).stdout();
  }

  private async mutationTargets(): Promise<MutationTarget[]> {
    return JSON.parse(await this.source.file("ci/mutation-targets.json").contents());
  }

  private chartWithDependencies(chart: Directory): Container {
    return dag
      .container()
      .from(helmImage)
      .withExec(["helm", "repo", "add", "nats", "https://nats-io.github.io/k8s/helm/charts/"])
      .withExec(["helm", "repo", "add", "redpanda", "https://charts.redpanda.com"])
      .withDirectory("/chart", chart)
      .withWorkdir("/chart")
      .withExec(["helm", "dependency", "build"]);
  }

  @func()
  projectSite(): Promise<string> {
    return this.siteWorkspace()
      .withExec(["node", "../ci/cli/projectSite.ts", "/no-reports", ".", "local", "riadmaouchi/PricingDemo", "/PricingDemo/"])
      .withExec(["npx", "astro", "build"])
      .withExec(["sh", "-c", "test -f dist/index.html && test -f dist/rules/index.html && test -f dist/decisions/index.html && test -f dist/guides/architecture/index.html && test -f dist/apis/instruments/index.html && test -f dist/badges/rules.json"])
      .stdout();
  }

  private siteWorkspace(): Container {
    return dag
      .container()
      .from(nodeImage)
      .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
      .withDirectory("/workspace/site", this.source.directory("site"), {
        exclude: ["node_modules", "dist", ".astro", "src/data", "src/content/docs/guides", "src/content/docs/decisions", "public/badges"],
      })
      .withDirectory("/workspace/ci", this.source.directory("ci"), { include: ["src", "cli", "stage-budget.json"] })
      .withDirectory("/workspace/docs", this.source.directory("docs"))
      .withDirectory("/workspace/api", this.source.directory("api"))
      .withFile("/workspace/benchmarks/allocation-budget.json", this.source.file("benchmarks/allocation-budget.json"))
      .withWorkdir("/workspace/site")
      .withExec(["npm", "ci", "--ignore-scripts", "--engine-strict"]);
  }

  private webWorkspace(): Container {
    return dag
      .container()
      .from(nodeImage)
      .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
      .withDirectory("/web", this.source.directory("web"), { exclude: ["node_modules", "dist"] })
      .withWorkdir("/web")
      .withExec(deskPackagesInstalled);
  }
}
