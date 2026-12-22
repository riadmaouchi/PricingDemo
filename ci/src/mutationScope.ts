export type CoverageAnalysis = "perTest" | "perTestInIsolation";

export type MutationTarget = { testProject: string; project: string; breakAt?: number; coverageAnalysis?: CoverageAnalysis };

export type MutationScope = { kind: "wholeProject" } | { kind: "files"; names: string[] } | { kind: "nothing" };

const testNameSuffixes = ["PropertiesTests.cs", "Properties.cs", "Tests.cs", "Test.cs"];

const fileNameOf = (path: string) => path.split("/").pop() ?? path;

const hostComposition = "Program.cs";

export function subjectNameOf(testFile: string): string | null {
  const name = fileNameOf(testFile);
  const suffix = testNameSuffixes.find((candidate) => name.endsWith(candidate) && name.length > candidate.length);
  return suffix === undefined ? null : `${name.slice(0, -suffix.length)}.cs`;
}

export function mutationScopeOf(target: MutationTarget, files: string): MutationScope {
  if (files === "*") {
    return { kind: "wholeProject" };
  }
  const changed = files.split(",").map((file) => file.trim()).filter((file) => file.endsWith(".cs"));
  const projectFolder = `/${target.project.replace(/\.csproj$/, "")}/`;
  const ofTheProject = changed.filter((file) => file.startsWith("src/") && file.includes(projectFolder));
  const sources = ofTheProject.filter((file) => fileNameOf(file) !== hostComposition).map(fileNameOf);
  const tests = changed.filter((file) => file.startsWith(`${target.testProject}/`));
  const subjects = tests.flatMap((file) => subjectNameOf(file) ?? []);
  const names = [...new Set([...sources, ...subjects])].sort((left, right) => left.localeCompare(right));
  if (names.length > 0) {
    return { kind: "files", names };
  }
  return tests.length > 0 || ofTheProject.length > 0 ? { kind: "nothing" } : { kind: "wholeProject" };
}

export function mutationSessionsPerTarget(processes: number, targets: number): number {
  return Math.max(2, Math.floor(processes / Math.max(1, targets)));
}

export const isolationConfigFile = "stryker-isolation.json";

export function strykerConfigOf(target: MutationTarget): string | null {
  return target.coverageAnalysis === undefined
    ? null
    : `${JSON.stringify({ "stryker-config": { "coverage-analysis": target.coverageAnalysis } }, null, 2)}\n`;
}

export function strykerOptionsOf(target: MutationTarget): string[] {
  return [
    "--test-runner",
    "mtp",
    ...(strykerConfigOf(target) === null ? [] : ["--config-file", isolationConfigFile]),
    "--break-at",
    String(target.breakAt ?? 80),
  ];
}
