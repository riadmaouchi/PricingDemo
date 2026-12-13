export const allGroups = ["dotnet", "quality", "concurrency", "mutation", "desk", "integration", "images", "deployment", "contracts", "static", "benchmarks"];
export const pipelineGroups = allGroups.filter((group) => group !== "benchmarks");
export const everyProject = "*";
export const pipelineCanaryProject = "Positions.Entities";

const integrationTestSuffixes = [".IntegrationTests", ".ContractTests"];
const analysedCode = ["src/", "tests/", "benchmarks/", "api/", "web/", "ci/", "deploy/", "eng/"];
const deskImageInputs = new Set(["web/Dockerfile", "web/nginx.conf", "web/package.json", "web/package-lock.json"]);
const dependencyFiles = new Set(["packages.lock.json", "package-lock.json", "package.json", "Directory.Packages.props", "nuget.config", "dotnet-tools.json", "mise.toml", "mise.lock"]);
const sharedDotnetInputs = new Set(["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json", "PricingDemo.slnx", "dotnet-tools.json"]);
const dotnetSources = ["src/", "tests/", "benchmarks/", "api/"];
const pipelineSources = [".github/", "ci/"];

export interface CiPlan {
  groups: string[];
  mutatedProjects: string;
  mutatedFiles: string;
  inspectsCode: boolean;
  auditsDependencies: boolean;
  mutatesDesk: boolean;
}

export interface ProjectsUnderTest {
  mutated: ReadonlySet<string>;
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

export function plan(changedFiles: string[], runsEverything: boolean, projects: ProjectsUnderTest): CiPlan {
  if (runsEverything) {
    return { groups: allGroups, mutatedProjects: everyProject, mutatedFiles: everyProject, inspectsCode: true, auditsDependencies: true, mutatesDesk: true };
  }
  if (changedFiles.some((path) => startsWithAny(path, pipelineSources))) {
    return { groups: pipelineGroups, mutatedProjects: pipelineCanaryProject, mutatedFiles: everyProject, inspectsCode: true, auditsDependencies: true, mutatesDesk: true };
  }

  const groups = new Set<string>();
  const mutated = new Set<string>();
  const add = (...names: string[]) => names.forEach((name) => groups.add(name));
  for (const path of changedFiles) {
    const project = projectOf(path);
    if (sharedDotnetInputs.has(path) || nameOf(path) === "packages.lock.json") {
      add("dotnet", "concurrency", "mutation", "integration", "images", "contracts", "static");
      mutated.add(pipelineCanaryProject);
    } else if (path.startsWith("benchmarks/")) {
      add("benchmarks", "dotnet", "contracts");
    } else if (path.startsWith("tests/") && project !== undefined && integrationTestSuffixes.some((suffix) => project.endsWith(suffix))) {
      add("integration", "contracts", "static");
    } else if (path.startsWith("tests/")) {
      add("dotnet", "contracts", "static");
      if (project !== undefined && projects.mutated.has(project)) {
        add("mutation");
        mutated.add(project);
      }
    } else if (startsWithAny(path, dotnetSources)) {
      add("dotnet", "integration", "contracts", "static");
      if (changesDependencies(path)) {
        add("images");
      }
      if (project !== undefined && projects.mutated.has(project)) {
        add("mutation");
        mutated.add(project);
      }
    } else if (path.startsWith("web/")) {
      add("desk", "static");
      if (deskImageInputs.has(path)) {
        add("images");
      }
    } else if (path.startsWith("deploy/") || path.startsWith("eng/")) {
      add("deployment", "static");
      if (changesDependencies(path)) {
        add("images");
      }
    } else {
      add("static");
    }
  }

  if (changedFiles.some((path) => startsWithAny(path, analysedCode) || sharedDotnetInputs.has(path))) {
    add("quality");
  }
  if (changedFiles.some((path) => projects.explored.has(projectOf(path) ?? ""))) {
    add("concurrency");
  }
  return {
    groups: inOrder(groups),
    mutatedProjects: [...mutated].sort().join(","),
    mutatedFiles: changedFiles.filter((path) => path.startsWith("src/") && path.endsWith(".cs")).sort().join(","),
    auditsDependencies: changedFiles.some(changesDependencies),
    inspectsCode: changedFiles.some(
      (path) => path.endsWith(".cs") || path.endsWith(".csproj") || path.endsWith(".editorconfig") || sharedDotnetInputs.has(path) || path === "eng/code-inspection-baseline.json",
    ),
    mutatesDesk: groups.has("desk"),
  };
}

export function afterMerge(planned: CiPlan, changedFiles: string[]): CiPlan {
  const buildsImages = changedFiles.some((path) => startsWithAny(path, ["src/", "web/"]));
  const groups = new Set(planned.groups.filter((group) => group !== "mutation"));
  if (buildsImages) {
    groups.add("images");
  }
  return { ...planned, groups: inOrder(groups) };
}

export interface MutationTarget {
  project: string;
  testProject: string;
}

export interface CoyoteRewriting {
  Assemblies: string[];
}

export function projectsUnderTest(mutationTargets: MutationTarget[], coyoteRewriting: CoyoteRewriting): ProjectsUnderTest {
  return {
    mutated: new Set(mutationTargets.flatMap((target) => [target.project.replace(/\.csproj$/, ""), nameOf(target.testProject)])),
    explored: new Set([...coyoteRewriting.Assemblies.map((assembly) => assembly.replace(/\.dll$/, "")), "Concurrency.Tests"]),
  };
}

export function planOfCommandLine(arguments_: string[], changedFilesText: string, readJson: (path: string) => unknown): CiPlan {
  const [scope, merge] = arguments_;
  const runsEverything = scope === "everything";
  const changed = changedFilesText.split("\n").map((line) => line.trim()).filter((line) => line.length > 0);
  const planned = plan(changed, runsEverything, projectsUnderTest(readJson("ci/mutation-targets.json") as MutationTarget[], readJson("tests/Concurrency.Tests/rewrite.coyote.json") as CoyoteRewriting));
  return merge === "merged" && !runsEverything ? afterMerge(planned, changed) : planned;
}
