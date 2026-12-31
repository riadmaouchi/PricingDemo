import { touchesAnApi } from "./changedScenarios.ts";
import { belongsToThePipeline, changesHowTestsRun, changesTheDesktopCheck, changesTheFormatCheck, groupsOfPipelineChange, type PipelineFiles } from "./pipelineChecks.ts";
import { type DotnetProject, everyTestProject, testedProjects } from "./testedProjects.ts";

export const weeklyGroups = ["benchmarks", "time-travel", "stability", "recovery", "mesh"];
export const ownMutationGroups = ["mutation-pricing-grains", "mutation-quoting-grains"];
export const allGroups = ["quality", "concurrency", "mutation", ...ownMutationGroups, "desk", "desk-mutation", "images", "deployment", "platform", "contracts", "static", ...weeklyGroups];
export const pipelineGroups = allGroups.filter((group) => ![...weeklyGroups, ...ownMutationGroups].includes(group));
export const groupsAfterMerge = ["quality", "images"];
const withoutTheSharedDeskMutation = (groups: readonly string[]) => groups.filter((group) => group !== "desk-mutation");
export const nightlyGroups = withoutTheSharedDeskMutation(pipelineGroups).filter((group) => group !== "mutation");
export const releaseGroups = ["deployment", "static"];
export const everyProject = "*";
export const pipelineCanaryProject = "Positions.Entities";
export const pipelineDeskCanaryFile = "packages/desk-kit/src/desk/spotIndex.ts";

const deskSourceRoots = ["web/packages/desk-kit/src/", "web/apps/client/src/", "web/apps/cockpit/src/", "web/apps/exploration/src/"];
const deskFilesNeverMutated = [
  /\.test\.tsx?$/,
  /\.generated\.ts$/,
  /\.testkit\.ts$/,
  /^apps\/cockpit\/src\/main\.tsx$/,
  /^packages\/desk-kit\/src\/i18n\/messages\.ts$/,
  /^packages\/desk-kit\/src\/shell\/(gridTheme|deskTheme|gridModules)\.ts$/,
  /^packages\/desk-kit\/src\/components\/ui\//,
];

const integrationTestSuffixes = [".IntegrationTests", ".ContractTests"];
const serviceCompilation = "deploy/base-images/services.proj";
const analysedCode = ["src/", "tests/", "benchmarks/", "api/", "web/", "ci/", "deploy/", "eng/"];
const deskImageInputs = new Set(["web/Dockerfile", "web/nginx.conf", "web/package.json", "web/package-lock.json"]);
const dependencyFiles = new Set(["packages.lock.json", "package-lock.json", "package.json", "Directory.Packages.props", "nuget.config", "dotnet-tools.json", "mise.toml", "mise.lock", "Cargo.toml", "Cargo.lock"]);
const sharedDotnetInputs = new Set(["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json", "PricingDemo.slnx", "dotnet-tools.json"]);
const dotnetSources = ["src/", "tests/", "benchmarks/", "api/"];
const pipelineSources = [".github/", "ci/"];
const simulatedPlatformInputs = ["web/", "src/Gateway/", "deploy/helm/", "deploy/environments/", "deploy/helmfile.yaml.gotmpl"];
const meshInputs = ["deploy/mesh/", "deploy/helm/cluster-baseline/", "deploy/helm/pricing-platform/templates/network-policies.yaml", "deploy/helm/pricing-platform/templates/broker-and-database-network-policies.yaml", "ci/src/serviceMesh.ts"];
const neverServedByThePlatform = /^web\/(packages|apps)\/.*(\.test\.tsx?|\.testkit\.ts|\.stories\.tsx)$/;
const compiledSources = ["src/", "tests/", "benchmarks/", "web/"];

export const buildsCode = (changedFiles: string[]) =>
  changedFiles.some((path) => startsWithAny(path, [...compiledSources, ...pipelineSources]) || sharedDotnetInputs.has(path));

export interface CiPlan {
  groups: string[];
  mutatedProjects: string;
  mutatedFiles: string;
  inspectsCode: boolean;
  formattedFiles: string;
  auditsDependencies: boolean;
  checksDesktopShell: boolean;
  mutatesDesk: boolean;
  mutatedDeskFiles: string;
  testedProjects: string;
  measuresDesk: boolean;
  builds: boolean;
}

export interface ProjectsUnderTest {
  mutated: ReadonlySet<string>;
  ownMutationGroups: ReadonlyMap<string, readonly string[]>;
  explored: ReadonlySet<string>;
}

const nameOf = (path: string) => path.split("/").at(-1) ?? path;

const startsWithAny = (path: string, prefixes: readonly string[]) => prefixes.some((prefix) => path.startsWith(prefix));

export function projectOf(path: string): string | undefined {
  const parts = path.split("/");
  if (parts.length >= 3 && parts[0] === "src") {
    return parts[2];
  }
  if (parts.length >= 2 && parts[0] === "tests") {
    return parts[1];
  }
  return undefined;
}

export function changesDependencies(path: string): boolean {
  const name = nameOf(path);
  return dependencyFiles.has(name) || name.startsWith("Dockerfile") || name.endsWith(".csproj");
}

const inOrder = (groups: ReadonlySet<string>) => allGroups.filter((group) => groups.has(group));

interface ChangeImpact {
  groups: string[];
  mutated?: string;
}

function ordinal(left: string, right: string): number {
  if (left === right) {
    return 0;
  }
  return left < right ? -1 : 1;
}

const isIntegrationTestProject = (project: string | undefined) => project !== undefined && integrationTestSuffixes.some((suffix) => project.endsWith(suffix));

const isHostConfiguration = (path: string) => /^appsettings(\.\w+)?\.json$/.test(nameOf(path));

function mutationOf(project: string | undefined, projects: ProjectsUnderTest): ChangeImpact {
  return project !== undefined && projects.mutated.has(project) ? { groups: ["mutation"], mutated: project } : { groups: [] };
}

function impactOf(path: string, projects: ProjectsUnderTest): ChangeImpact[] {
  const project = projectOf(path);
  const imagesWhenDependencies = changesDependencies(path) ? ["images"] : [];
  if (sharedDotnetInputs.has(path) || nameOf(path) === "packages.lock.json") {
    return [{ groups: ["quality", "concurrency", "mutation", "images", "contracts", "static"], mutated: pipelineCanaryProject }];
  }
  if (path.startsWith("benchmarks/")) {
    return [{ groups: ["benchmarks", "quality", "contracts", "static"] }];
  }
  if (path.startsWith("tests/") && isIntegrationTestProject(project)) {
    return [{ groups: ["quality", "contracts", "static"] }];
  }
  if (path.startsWith("tests/")) {
    return [{ groups: ["quality", "contracts", "static"] }, mutationOf(project, projects)];
  }
  if (startsWithAny(path, dotnetSources)) {
    return [{ groups: ["quality", "contracts", "static", ...imagesWhenDependencies] }, ...(isHostConfiguration(path) ? [] : [mutationOf(project, projects)])];
  }
  if (path.startsWith("web/")) {
    return [{ groups: ["desk", "static", ...(deskImageInputs.has(path) ? ["images"] : [])] }];
  }
  if (path.startsWith("desktop/")) {
    return [{ groups: ["static"] }];
  }
  if (path === serviceCompilation) {
    return [{ groups: ["images", "deployment", "platform", "static"] }];
  }
  if (startsWithAny(path, ["deploy/", "eng/"])) {
    return [{ groups: ["deployment", "static", ...imagesWhenDependencies] }];
  }
  return [{ groups: ["static"] }];
}

export function deskFilesToMutate(changedFiles: string[], deskFileExists: (path: string) => boolean = () => true, testsOnlyAddedTo: ReadonlySet<string> = new Set()): string[] {
  const subjects = changedFiles
    .filter((path) => !testsOnlyAddedTo.has(path))
    .filter((path) => startsWithAny(path, deskSourceRoots) && /\.tsx?$/.test(path))
    .map((path) => path.slice("web/".length).replace(/\.test(\.tsx?)$/, "$1"));
  return [...new Set(subjects)].filter((path) => !deskFilesNeverMutated.some((pattern) => pattern.test(path)) && deskFileExists(path)).sort(ordinal);
}

const inspectsCodeFor = (path: string) =>
  [".cs", ".csproj", ".editorconfig"].some((extension) => path.endsWith(extension)) || sharedDotnetInputs.has(path) || path === "eng/code-inspection-baseline.json";

const setsFormattingRules = (path: string) => path.endsWith(".editorconfig") || sharedDotnetInputs.has(path);

export function filesToFormat(changedFiles: string[]): string {
  const changedCode = changedFiles.filter((path) => path.endsWith(".cs"));
  return changedCode.length === 0 || changedFiles.some(setsFormattingRules) ? everyProject : [...changedCode].sort(ordinal).join(",");
}

function formattedFilesOf(changedFiles: string[], groups: ReadonlySet<string>, changesThePipelineCheck: boolean): string {
  if (changesThePipelineCheck) {
    return everyProject;
  }
  return groups.has("contracts") || changedFiles.some(setsFormattingRules) ? filesToFormat(changedFiles) : "";
}

const meshGroupsOf = (changedFiles: readonly string[]) => (changedFiles.some((path) => startsWithAny(path, meshInputs)) ? ["mesh"] : []);

export function plan(
  changedFiles: string[],
  runsEverything: boolean,
  projects: ProjectsUnderTest,
  deskFileExists: (path: string) => boolean = () => true,
  dotnetProjects: readonly DotnetProject[] = [],
  pipelineFiles: PipelineFiles = new Map(),
  testsOnlyAddedTo: ReadonlySet<string> = new Set(),
): CiPlan {
  if (runsEverything) {
    return { groups: withoutTheSharedDeskMutation(allGroups), mutatedProjects: everyProject, mutatedFiles: everyProject, inspectsCode: true, formattedFiles: everyProject, auditsDependencies: true, checksDesktopShell: true, mutatesDesk: true, mutatedDeskFiles: everyProject, testedProjects: everyTestProject, measuresDesk: true, builds: true };
  }
  const pipelineImpacts = changedFiles.filter(belongsToThePipeline).map((path) => groupsOfPipelineChange(path, pipelineFiles));
  if (pipelineImpacts.includes("every group")) {
    const deskFiles = deskFilesToMutate(changedFiles, deskFileExists, testsOnlyAddedTo);
    return {
      groups: [...pipelineGroups, ...meshGroupsOf(changedFiles)],
      mutatedProjects: pipelineCanaryProject,
      mutatedFiles: everyProject,
      inspectsCode: true,
      formattedFiles: everyProject,
      auditsDependencies: true,
      checksDesktopShell: true,
      mutatesDesk: true,
      mutatedDeskFiles: (deskFiles.length > 0 ? deskFiles : [pipelineDeskCanaryFile]).join(","),
      testedProjects: everyTestProject,
      measuresDesk: true,
      builds: true,
    };
  }

  const pipelineGroupsToRun = new Set(pipelineImpacts.flat());
  const impacts = changedFiles.flatMap((path) => impactOf(path, projects));
  const groups = new Set([...impacts.flatMap((impact) => impact.groups), ...pipelineGroupsToRun, ...meshGroupsOf(changedFiles)]);
  if (changedFiles.some((path) => touchesAnApi(path) || (startsWithAny(path, simulatedPlatformInputs) && !neverServedByThePlatform.test(path)))) {
    groups.add("platform");
  }
  if (changedFiles.some((path) => startsWithAny(path, analysedCode) || sharedDotnetInputs.has(path))) {
    groups.add("quality");
  }
  if (changedFiles.some((path) => projects.explored.has(projectOf(path) ?? ""))) {
    groups.add("concurrency");
  }
  const mutated = new Set(impacts.flatMap((impact) => (impact.mutated === undefined ? [] : [impact.mutated])));
  const mutatesTheCanary = pipelineGroupsToRun.has("mutation") && mutated.size === 0;
  const readsEveryFile = mutated.size === 0 && (mutatesTheCanary || pipelineGroupsToRun.has("contracts"));
  const changedDeskFiles = deskFilesToMutate(changedFiles, deskFileExists, testsOnlyAddedTo);
  const mutatedDeskFiles = pipelineGroupsToRun.has("desk-mutation") && changedDeskFiles.length === 0 ? [pipelineDeskCanaryFile] : changedDeskFiles;
  if (mutatedDeskFiles.length > 0) {
    groups.add("desk-mutation");
  }
  return {
    groups: inOrder(groups),
    mutatedProjects: mutatesTheCanary ? pipelineCanaryProject : [...mutated].sort(ordinal).join(","),
    mutatedFiles: readsEveryFile ? everyProject : changedFiles.filter((path) => (path.startsWith("src/") || path.startsWith("tests/")) && path.endsWith(".cs")).sort(ordinal).join(","),
    auditsDependencies: changedFiles.some(changesDependencies) || pipelineGroupsToRun.has("images"),
    checksDesktopShell: changedFiles.some((path) => path.startsWith("desktop/") || changesTheDesktopCheck(path, pipelineFiles)),
    inspectsCode: changedFiles.some(inspectsCodeFor) || pipelineGroupsToRun.has("contracts"),
    formattedFiles: formattedFilesOf(changedFiles, groups, pipelineGroupsToRun.has("contracts") || changedFiles.some((path) => changesTheFormatCheck(path, pipelineFiles))),
    mutatesDesk: mutatedDeskFiles.length > 0,
    mutatedDeskFiles: mutatedDeskFiles.join(","),
    testedProjects: changedFiles.some((path) => changesHowTestsRun(path, pipelineFiles)) ? everyTestProject : testedProjects(changedFiles, dotnetProjects),
    measuresDesk: groups.has("desk") || changedFiles.some((path) => changesHowTestsRun(path, pipelineFiles)),
    builds: buildsCode(changedFiles),
  };
}

export function afterMerge(planned: CiPlan, changedFiles: string[]): CiPlan {
  const buildsImages = changedFiles.some((path) => startsWithAny(path, ["src/", "web/"]));
  const groups = new Set(planned.groups.filter((group) => groupsAfterMerge.includes(group)));
  if (buildsImages) {
    groups.add("images");
  }
  return {
    ...planned,
    groups: inOrder(groups),
    mutatedProjects: "",
    mutatedFiles: "",
    mutatesDesk: false,
    mutatedDeskFiles: "",
    testedProjects: groups.has("quality") ? everyTestProject : planned.testedProjects,
    measuresDesk: groups.has("quality"),
  };
}

export function nightly(changedSinceTheLastNight: string[], projects: ProjectsUnderTest): CiPlan {
  const mutated = new Set(changedSinceTheLastNight.flatMap((path) => mutationOf(projectOf(path), projects).mutated ?? []));
  return {
    groups: inOrder(new Set([...nightlyGroups, ...[...mutated].flatMap((project) => projects.ownMutationGroups.get(project) ?? ["mutation"])])),
    mutatedProjects: [...mutated].sort(ordinal).join(","),
    mutatedFiles: mutated.size > 0 ? everyProject : "",
    inspectsCode: true,
    formattedFiles: everyProject,
    auditsDependencies: true,
    checksDesktopShell: true,
    mutatesDesk: true,
    mutatedDeskFiles: everyProject,
    testedProjects: everyTestProject,
    measuresDesk: true,
    builds: true,
  };
}

export function releasePullRequest(): CiPlan {
  return {
    groups: releaseGroups,
    mutatedProjects: "",
    mutatedFiles: "",
    inspectsCode: false,
    formattedFiles: "",
    auditsDependencies: false,
    checksDesktopShell: true,
    mutatesDesk: false,
    mutatedDeskFiles: "",
    testedProjects: "",
    measuresDesk: false,
    builds: false,
  };
}

export interface MutationTarget {
  project: string;
  ownGroup?: string;
  testProject: string;
}

export interface CoyoteRewriting {
  Assemblies: string[];
}

function ownMutationGroupsOf(mutationTargets: MutationTarget[]): Map<string, string[]> {
  const groups = new Map<string, string[]>();
  for (const { project, testProject, ownGroup } of mutationTargets) {
    if (ownGroup !== undefined) {
      for (const name of [project.replace(/\.csproj$/, ""), nameOf(testProject)]) {
        groups.set(name, [...(groups.get(name) ?? []), ownGroup]);
      }
    }
  }
  return groups;
}

export function projectsUnderTest(mutationTargets: MutationTarget[], coyoteRewriting: CoyoteRewriting): ProjectsUnderTest {
  return {
    mutated: new Set(mutationTargets.flatMap((target) => [target.project.replace(/\.csproj$/, ""), nameOf(target.testProject)])),
    ownMutationGroups: ownMutationGroupsOf(mutationTargets),
    explored: new Set([...coyoteRewriting.Assemblies.map((assembly) => assembly.replace(/\.dll$/, "")), "Concurrency.Tests"]),
  };
}

export function planOfCommandLine(
  arguments_: string[],
  changedFilesText: string,
  readJson: (path: string) => unknown,
  deskFileExists: (path: string) => boolean = () => true,
  dotnetProjects: readonly DotnetProject[] = [],
  pipelineFiles: PipelineFiles = new Map(),
  testsOnlyAddedTo: ReadonlySet<string> = new Set(),
): CiPlan {
  const [scope, merge] = arguments_;
  if (scope === "release") {
    return releasePullRequest();
  }
  const runsEverything = scope === "everything";
  const changed = changedFilesText.split("\n").map((line) => line.trim()).filter((line) => line.length > 0);
  const projects = projectsUnderTest(readJson("ci/mutation-targets.json") as MutationTarget[], readJson("tests/Concurrency.Tests/rewrite.coyote.json") as CoyoteRewriting);
  if (scope === "nightly") {
    return nightly(changed, projects);
  }
  const planned = plan(changed, runsEverything, projects, deskFileExists, dotnetProjects, pipelineFiles, testsOnlyAddedTo);
  return merge === "merged" && !runsEverything ? afterMerge(planned, changed) : planned;
}
