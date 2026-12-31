import { setTimeout } from "node:timers/promises";
import { argument, type Container, dag, type Directory, type File, func, object, type Platform, type Secret, type Socket } from "@dagger.io/dagger";
import { benchmarkAllocationBudget, benchmarks } from "./checks/benchmarks.js";
import { build, buildGate } from "./checks/buildGate.js";
import { codeFormat } from "./checks/codeFormat.js";
import { concurrencyTests } from "./checks/concurrency.js";
import { codeInspection, codeInspectionCache, codeInspectionReport, contractingMigrations, messageBreakingChanges, migrationsHoldNoLongLock, openApiBreakingChanges, openApiDocuments, openApiLint, protoBreakingChanges, protoLint } from "./checks/contracts.js";
import { dependencyAudit, prereleasePackages } from "./checks/dependencies.js";
import { supportingChartsChecks, deploymentChecks, helmLint, helmUnitTests, kubernetesConfigScan, managedDatabaseRoles, serviceObjectiveRules } from "./checks/deployment.js";
import { deskChecks, deskInRealBrowsers, deskLoad, deskStoryReferences, webChecks, webSecurityHeaders } from "./checks/deskChecks.js";
import { deskMutation, webMutationTests } from "./checks/deskMutation.js";
import { deskBuild } from "./checks/deskWorkspace.js";
import { migrationsMatchTheModel } from "./checks/dotnetTests.js";
import { compiledWorkspace, dotnetWorkspace } from "./checks/dotnetWorkspace.js";
import { chiseledBaseImage, dotnetProfilerImage, keycloakImage, marketHistoryDatabaseImage, serviceImages, webImage } from "./checks/imageRecipes.js";
import { buildImages, scanImages, serviceImagesStart } from "./checks/images.js";
import { forgetReports, keptReports, withKeptFigures } from "./checks/keptReports.js";
import { mutationTests } from "./checks/mutation.js";
import type { Pipeline } from "./checks/pipeline.js";
import { helmInstallTest, recoveryAndRestoreTests, screensOfTheProjectSite, simulatedPlatformEndToEndTests, strictMeshTests } from "./checks/platform.js";
import { everyTest, grainTests, integrationTests, qualityAnalysis } from "./checks/quality.js";
import { provenancePredicates, publish, publishCiImages, publishHelmCharts, publishSignedImages, softwareBillsOfMaterials, vexDocuments, vulnerabilityReports } from "./checks/release.js";
import { projectSite } from "./checks/site.js";
import { reproducibleServiceBuilds, stabilityTests, timeTravelTests } from "./checks/stability.js";
import { ciModuleTests, desktopShell, engToolTests, lineEndings, secretScan, staticAnalysis, workflowSecurity, workflowSyntax, workstationToolingScript } from "./checks/statics.js";
import { reportWatches } from "./checks/watches.js";
import { scenariosAfterTheSmokeTests, smokeTestPassesOf } from "./platformInstall.js";
import { againWhenADownloadIsRefused } from "./refusedDownloads.js";
import { mergedSarif } from "./sarifReports.js";
import { groupSummary, outcomeOfTrx, type TestRunOutcome } from "./testReports.js";

const checkGroups = ["quality", "concurrency", "mutation", "mutation-pricing-grains", "mutation-quoting-grains", "desk", "desk-mutation", "images", "deployment", "platform", "contracts", "static", "benchmarks", "time-travel", "stability", "recovery", "mesh", "watches"];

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
        ".inspection-cache",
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

  private pipeline(): Pipeline {
    return { source: this.source, auditsPackagesOnRestore: this.auditsPackagesOnRestore, buildsARelease: this.buildsARelease };
  }

  @func()
  dotnetWorkspace(sdkImage?: string, platform?: Platform): Container {
    return dotnetWorkspace(this.pipeline(), sdkImage, platform);
  }

  @func()
  compiledWorkspace(): Container {
    return compiledWorkspace(this.pipeline());
  }

  @func()
  build(): Promise<string> {
    return build(this.pipeline());
  }

  @func()
  buildGate(): Promise<string> {
    return buildGate(this.pipeline());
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
    checksDesktopShell = true,
    inspectionCache?: Directory,
    formattedFiles = "*",
    changedScenarios = "",
    measuresDesk = true,
  ): Promise<Directory> {
    let passed = true;
    let detail: string;
    try {
      detail = await againWhenADownloadIsRefused(() => {
        forgetReports();
        return this.checkGroup(
          group, dockerSocket, testcontainersHost, contractBaseline, mutatedProjects, mutatedFiles, inspectsCode, auditsDependencies,
          qualityToken, pullRequest, pullRequestBranch, pullRequestBase, branch, explorationIterations, breakingChangeDeclared, testedProjects, benchmarkClasses,
          ciImages, ciImagesUsername, ciImagesToken, checksDesktopShell, inspectionCache, formattedFiles, changedScenarios, measuresDesk,
        );
      }, (seconds) => setTimeout(seconds * 1000));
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
    return withKeptFigures(reports).withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary(group, passed, detail, outcomes, keptReports.flaky, keptReports.notes));
  }

  @func()
  timeTravelTests(daysAhead = 365, onlyProject = ""): Promise<string> {
    return timeTravelTests(this.pipeline(), daysAhead, onlyProject);
  }

  @func()
  stabilityTests(repetitions = 3): Promise<string> {
    return stabilityTests(this.pipeline(), repetitions);
  }

  @func()
  everyTest(testedProjects = "*"): Promise<string> {
    return everyTest(this.pipeline(), testedProjects);
  }

  @func()
  qualityAnalysis(token: Secret, pullRequest = "", pullRequestBranch = "", pullRequestBase = "", branch = "", testedProjects = "*", measuresDesk = true): Promise<string> {
    return qualityAnalysis(this.pipeline(), token, pullRequest, pullRequestBranch, pullRequestBase, branch, testedProjects, measuresDesk);
  }

  @func()
  migrationsMatchTheModel(compiled?: Container): Promise<string> {
    return migrationsMatchTheModel(this.pipeline(), compiled);
  }

  @func()
  grainTests(): Promise<string> {
    return grainTests(this.pipeline());
  }

  @func()
  concurrencyTests(explorationIterations = 300): Promise<string> {
    return concurrencyTests(this.pipeline(), explorationIterations);
  }

  @func()
  integrationTests(
    dockerSocket?: Socket,
    testcontainersHost = "host.docker.internal",
    dockerHost = "",
    onlyProject = "",
    withOwnDockerEngine = false,
  ): Promise<string> {
    return integrationTests(this.pipeline(), dockerSocket, testcontainersHost, dockerHost, onlyProject, withOwnDockerEngine);
  }

  @func()
  mutationTests(projects = "*", files = "*", group = ""): Promise<Directory> {
    return mutationTests(this.pipeline(), projects, files, group);
  }

  @func()
  benchmarks(classes = ""): Directory {
    return benchmarks(this.pipeline(), classes);
  }

  @func()
  benchmarkAllocationBudget(classes = ""): Promise<string> {
    return benchmarkAllocationBudget(this.pipeline(), classes);
  }

  @func()
  codeFormat(files = "*"): Promise<string> {
    return codeFormat(this.pipeline(), files);
  }

  @func()
  codeInspectionReport(files = "*"): File {
    return codeInspectionReport(this.pipeline(), files);
  }

  @func()
  codeInspectionCache(previousCache?: Directory): Directory {
    return codeInspectionCache(this.pipeline(), previousCache);
  }

  @func()
  codeInspection(files = "*", cacheOfTheNight?: Directory): Promise<string> {
    return codeInspection(this.pipeline(), files, cacheOfTheNight);
  }

  @func()
  openApiDocuments(): Directory {
    return openApiDocuments(this.pipeline());
  }

  @func()
  openApiLint(): Promise<string> {
    return openApiLint(this.pipeline());
  }

  @func()
  openApiBreakingChanges(baseline: Directory): Promise<string> {
    return openApiBreakingChanges(this.pipeline(), baseline);
  }

  @func()
  protoLint(): Promise<string> {
    return protoLint(this.pipeline());
  }

  @func()
  protoBreakingChanges(baseline: Directory): Promise<string> {
    return protoBreakingChanges(this.pipeline(), baseline);
  }

  @func()
  messageBreakingChanges(baseline: Directory): Promise<string> {
    return messageBreakingChanges(this.pipeline(), baseline);
  }

  @func()
  helmLint(): Promise<string> {
    return helmLint(this.pipeline());
  }

  @func()
  deploymentChecks(): Promise<string> {
    return deploymentChecks(this.pipeline());
  }

  @func()
  serviceObjectiveRules(): Promise<string> {
    return serviceObjectiveRules(this.pipeline());
  }

  @func()
  helmUnitTests(): Promise<string> {
    return helmUnitTests(this.pipeline());
  }

  @func()
  supportingChartsChecks(): Promise<string> {
    return supportingChartsChecks(this.pipeline());
  }

  @func()
  managedDatabaseRoles(): Promise<string> {
    return managedDatabaseRoles(this.pipeline());
  }

  @func()
  helmInstallTest(): Promise<string> {
    return helmInstallTest(this.pipeline());
  }

  @func()
  simulatedPlatformEndToEndTests(ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret, pullRequest = "", changedScenarios = ""): Promise<string> {
    return simulatedPlatformEndToEndTests(this.pipeline(), ciImages, ciImagesUsername, ciImagesToken, smokeTestPassesOf(pullRequest), scenariosAfterTheSmokeTests(pullRequest, changedScenarios));
  }

  @func()
  screensOfTheProjectSite(ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<Directory> {
    return screensOfTheProjectSite(this.pipeline(), ciImages, ciImagesUsername, ciImagesToken);
  }

  @func()
  recoveryAndRestoreTests(ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
    return recoveryAndRestoreTests(this.pipeline(), ciImages, ciImagesUsername, ciImagesToken);
  }

  @func()
  strictMeshTests(ciImages = "", ciImagesUsername = "", ciImagesToken?: Secret): Promise<string> {
    return strictMeshTests(this.pipeline(), ciImages, ciImagesUsername, ciImagesToken);
  }

  @func()
  publishCiImages(ciImages: string, username: string, token: Secret): Promise<string> {
    return publishCiImages(this.pipeline(), ciImages, username, token);
  }

  @func()
  publishHelmCharts(
    registry: string,
    username: string,
    password: Secret,
    version: string,
    identityToken: Secret,
  ): Promise<string> {
    return publishHelmCharts(this.pipeline(), registry, username, password, version, identityToken);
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
    return deskBuild(this.pipeline());
  }

  @func()
  webChecks(): Promise<string> {
    return webChecks(this.pipeline());
  }

  @func()
  deskInRealBrowsers(): Promise<string> {
    return deskInRealBrowsers(this.pipeline());
  }

  @func()
  deskStoryReferences(): Promise<string> {
    return deskStoryReferences(this.pipeline());
  }

  @func()
  webMutationTests(baseline?: Directory, mutatedFiles = "*"): Directory {
    return webMutationTests(this.pipeline(), baseline, mutatedFiles);
  }

  @func()
  chiseledBaseImage(target: string, platform?: Platform, archiveDay = new Date().toISOString().slice(0, 10)): Container {
    return chiseledBaseImage(this.pipeline(), target, platform, archiveDay);
  }

  @func()
  serviceImages(): Container[] {
    return serviceImages(this.pipeline());
  }

  @func()
  reproducibleServiceBuilds(): Promise<string> {
    return reproducibleServiceBuilds(this.pipeline());
  }

  @func()
  webImage(): Container {
    return webImage(this.pipeline());
  }

  @func()
  deskChecks(testedInQuality = false): Promise<Directory> {
    return deskChecks(this.pipeline(), testedInQuality);
  }

  @func()
  deskMutation(baseline: Directory, mutatedFiles = "*", longestMinutes = 160, partOfTheWholeDesk = false): Promise<Directory> {
    return deskMutation(this.pipeline(), baseline, mutatedFiles, longestMinutes, partOfTheWholeDesk);
  }

  @func()
  webSecurityHeaders(): Promise<string> {
    return webSecurityHeaders(this.pipeline());
  }

  @func()
  deskLoad(deskUrl: string, traders = 50, holdSeconds = 120, rampSeconds = 60): Promise<string> {
    return deskLoad(this.pipeline(), deskUrl, traders, holdSeconds, rampSeconds);
  }

  @func()
  keycloakImage(): Container {
    return keycloakImage(this.pipeline());
  }

  @func()
  marketHistoryDatabaseImage(): Container {
    return marketHistoryDatabaseImage(this.pipeline());
  }

  @func()
  dotnetProfilerImage(): Container {
    return dotnetProfilerImage(this.pipeline());
  }

  @func()
  scanImages(): Promise<string> {
    return scanImages(this.pipeline());
  }

  @func()
  serviceImagesStart(): Promise<string> {
    return serviceImagesStart(this.pipeline());
  }

  @func()
  buildImages(): Promise<string> {
    return buildImages(this.pipeline());
  }

  @func()
  publish(registry: string, username: string, password: Secret, tag: string): Promise<string[]> {
    return publish(this.pipeline(), registry, username, password, tag);
  }

  @func()
  dependencyAudit(): Promise<string> {
    return dependencyAudit(this.pipeline());
  }

  @func()
  secretScan(): Promise<string> {
    return secretScan(this.pipeline());
  }

  @func()
  staticAnalysis(): Promise<string> {
    return staticAnalysis(this.pipeline());
  }

  @func()
  kubernetesConfigScan(): Promise<string> {
    return kubernetesConfigScan(this.pipeline());
  }

  @func()
  softwareBillsOfMaterials(): Directory {
    return softwareBillsOfMaterials(this.pipeline());
  }

  @func()
  provenancePredicates(registry: string, tag: string, invocationId = "local"): Promise<Directory> {
    return provenancePredicates(this.pipeline(), registry, tag, invocationId);
  }

  @func()
  vulnerabilityReports(): Directory {
    return vulnerabilityReports(this.pipeline());
  }

  @func()
  vexDocuments(references: string[], timestamp: string): Promise<Directory> {
    return vexDocuments(this.pipeline(), references, timestamp);
  }

  @func()
  desktopShell(): Promise<string> {
    return desktopShell(this.pipeline());
  }

  @func()
  engToolTests(): Promise<string> {
    return engToolTests(this.pipeline());
  }

  @func()
  publishSignedImages(
    registry: string,
    username: string,
    password: Secret,
    tag: string,
    identityToken: Secret,
    invocationId = "local",
  ): Promise<string[]> {
    return publishSignedImages(this.pipeline(), registry, username, password, tag, identityToken, invocationId);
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
    checksDesktopShell = true,
    inspectionCache?: Directory,
    formattedFiles = "*",
    changedScenarios = "",
    measuresDesk = true,
  ): Promise<string> {
    this.auditsPackagesOnRestore = auditsDependencies;
    const mutationScoresOf = async (mutationGroup: string) => {
      const projects = await (await this.mutationTests(mutatedProjects, mutatedFiles, mutationGroup)).entries();
      return `mutation score of ${projects.length} projects at least their floor`;
    };
    const checksOf: Record<string, () => Promise<string>[]> = {
      concurrency: () => [this.concurrencyTests(explorationIterations)],
      quality: () => [qualityToken ? this.qualityAnalysis(qualityToken, pullRequest, pullRequestBranch, pullRequestBase, branch, testedProjects, measuresDesk) : this.everyTest(testedProjects)],
      benchmarks: () => [this.benchmarkAllocationBudget(benchmarkClasses)],
      "time-travel": () => [this.timeTravelTests()],
      stability: () => [this.stabilityTests(), this.reproducibleServiceBuilds()],
      mutation: () => [mutationScoresOf(group)],
      "mutation-pricing-grains": () => [mutationScoresOf(group)],
      "mutation-quoting-grains": () => [mutationScoresOf(group)],
      desk: () => [
        this.webChecks(),
        this.webSecurityHeaders(),
      ],
      "desk-mutation": () => [this.webMutationTests().entries().then(() => "desk mutation score at least 80")],
      watches: () => [this.dependencyAudit(), this.scanImages(), this.prereleasePackages()],
      images: () => [auditsDependencies ? this.scanImages() : this.buildImages(), this.serviceImagesStart()],
      platform: () => [this.simulatedPlatformEndToEndTests(ciImages, ciImagesUsername, ciImagesToken, pullRequest, changedScenarios)],
      recovery: () => [this.recoveryAndRestoreTests(ciImages, ciImagesUsername, ciImagesToken)],
      mesh: () => [this.strictMeshTests(ciImages, ciImagesUsername, ciImagesToken)],
      deployment: () => [this.kubernetesConfigScan(), this.helmLint(), this.helmUnitTests(), this.supportingChartsChecks(), this.managedDatabaseRoles(), this.deploymentChecks(), this.serviceObjectiveRules()],
      contracts: () => [
        ...(inspectsCode ? [this.codeInspection(mutatedFiles, inspectionCache)] : []),
        this.openApiLint(),
        this.protoLint(),
        ...(contractBaseline
          ? [this.openApiBreakingChanges(contractBaseline.directory("api")), this.protoBreakingChanges(contractBaseline), this.messageBreakingChanges(contractBaseline.directory("api"))].map((check) =>
              breakingChangeDeclared ? check.catch((breakingError: unknown) => acceptedBreakingChange(breakingError)) : check,
            )
          : []),
        ...(contractBaseline ? [this.contractingMigrations(contractBaseline), this.migrationsHoldNoLongLock(contractBaseline)] : []),
      ],
      static: () => [
        this.secretScan(),
        this.staticAnalysis(),
        ...(formattedFiles === "" ? [] : [this.codeFormat(formattedFiles)]),
        ...(auditsDependencies ? [this.dependencyAudit()] : []),
        this.engToolTests(),
        ...(checksDesktopShell ? [this.desktopShell()] : []),
        this.ciModuleTests(),
        this.projectSite(),
        this.workstationToolingScript(),
        this.lineEndings(),
        this.workflowSyntax(),
        this.workflowSecurity(),
      ],
    };
    const checksOfGroup = checksOf[group];
    if (!checksOfGroup) {
      throw new Error(`Unknown check group ${group}; known groups: ${checkGroups.join(", ")}.`);
    }
    return (await Promise.all(checksOfGroup())).join("\n");
  }

  @func()
  reportWatches(advisoriesPassed: boolean, durationsPassed: boolean, runUrl: string, repository: string, token: Secret, durationReport = ""): Promise<string> {
    return reportWatches({ advisoriesPassed, durationsPassed, durationReport }, runUrl, repository, token);
  }

  @func()
  workstationToolingScript(): Promise<string> {
    return workstationToolingScript(this.pipeline());
  }

  @func()
  contractingMigrations(baseline: Directory): Promise<string> {
    return contractingMigrations(this.pipeline(), baseline);
  }

  @func()
  migrationsHoldNoLongLock(baseline: Directory): Promise<string> {
    return migrationsHoldNoLongLock(this.pipeline(), baseline);
  }

  @func()
  workflowSyntax(): Promise<string> {
    return workflowSyntax(this.pipeline());
  }

  @func()
  workflowSecurity(): Promise<string> {
    return workflowSecurity(this.pipeline());
  }

  @func()
  lineEndings(): Promise<string> {
    return lineEndings(this.pipeline());
  }

  @func()
  prereleasePackages(): Promise<string> {
    return prereleasePackages(this.pipeline());
  }

  @func()
  ciModuleTests(): Promise<string> {
    return ciModuleTests(this.pipeline());
  }

  @func()
  projectSite(): Promise<string> {
    return projectSite(this.pipeline());
  }
}
