export type CoverageAnalysis = "perTest" | "perTestInIsolation";

export type MutationTarget = { testProject: string; project: string; breakAt?: number; coverageAnalysis?: CoverageAnalysis; ownGroup?: string };

export type MutationScope = { kind: "wholeProject" } | { kind: "files"; names: string[] } | { kind: "nothing" };

const testNameSuffixes = ["PropertiesTests.cs", "Properties.cs", "Tests.cs", "Test.cs"];

const fileNameOf = (path: string) => path.split("/").pop() ?? path;

const isComposition = (name: string) => name === "Program.cs" || name.endsWith("ServiceCollectionExtensions.cs");

export function subjectNameOf(testFile: string): string | null {
  const name = fileNameOf(testFile);
  const suffix = testNameSuffixes.find((candidate) => name.endsWith(candidate) && name.length > candidate.length);
  return suffix === undefined ? null : `${name.slice(0, -suffix.length)}.cs`;
}

const pathOf = (entry: string) => entry.split("#")[0] ?? entry;

const isOnlyAddedTo = (entry: string) => entry.split("#")[1] === "only-added-to";

const rangesOf = (entry: string): string[] =>
  (entry.split("#")[1] ?? "")
    .split("+")
    .filter((range) => /^\d+-\d+$/.test(range))
    .map((range) => `{${range.replace("-", "..")}}`);

export const mutatedFileNameOf = (name: string) => name.replace(/\{.*$/, "");

export function mutatePatternOf(name: string, source: string): string {
  const changed = /\{(\d+)\.\.(\d+)\}$/.exec(name);
  if (changed === null) {
    return `**/${name}`;
  }
  const text = source.replace(/^\uFEFF/, "");
  const starts = [0, ...[...text.matchAll(/\n/g)].map((lineBreak) => lineBreak.index + 1)];
  const first = starts[Number(changed[1]) - 1] ?? text.length;
  const last = starts[Number(changed[2])] ?? text.length;
  return `**/${mutatedFileNameOf(name)}{${first}..${last}}`;
}

export function mutationScopeOf(target: MutationTarget, files: string): MutationScope {
  if (files === "*") {
    return { kind: "wholeProject" };
  }
  const changed = files.split(",").map((file) => file.trim()).filter((file) => pathOf(file).endsWith(".cs"));
  const projectFolder = `/${target.project.replace(/\.csproj$/, "")}/`;
  const ofTheProject = changed.filter((file) => file.startsWith("src/") && file.includes(projectFolder));
  const sources = ofTheProject.filter((file) => !isComposition(fileNameOf(pathOf(file))));
  const tests = changed.filter((file) => file.startsWith(`${target.testProject}/`));
  const subjects = tests.filter((file) => !isOnlyAddedTo(file)).flatMap((file) => subjectNameOf(pathOf(file)) ?? []);
  const wholeFiles = new Set([...subjects, ...sources.filter((file) => rangesOf(file).length === 0).map((file) => fileNameOf(pathOf(file)))]);
  const changedLines = sources
    .filter((file) => !wholeFiles.has(fileNameOf(pathOf(file))))
    .flatMap((file) => rangesOf(file).map((range) => `${fileNameOf(pathOf(file))}${range}`));
  const names = [...new Set([...wholeFiles, ...changedLines])].sort((left, right) => left.localeCompare(right));
  if (names.length > 0) {
    return { kind: "files", names };
  }
  return tests.length > 0 || ofTheProject.length > 0 ? { kind: "nothing" } : { kind: "wholeProject" };
}

export const mutationGroup = "mutation";

export function targetsOfGroup(targets: readonly MutationTarget[], group: string, files: string): MutationTarget[] {
  const isSharedOutBetweenGroups = files === "*" && group !== "";
  return isSharedOutBetweenGroups ? targets.filter((target) => (target.ownGroup ?? mutationGroup) === group) : [...targets];
}

export function mutationSessionsOf(target: MutationTarget, targets: readonly MutationTarget[], processes: number): number {
  const isSlow = (candidate: MutationTarget) => candidate.coverageAnalysis === "perTestInIsolation";
  const sharing = isSlow(target) ? targets.filter(isSlow) : targets;
  return Math.max(2, Math.floor(processes / Math.max(1, sharing.length)));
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
