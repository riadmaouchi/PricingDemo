import { matchesGlob } from "node:path";

export const wholeDeskMutationParts = 4;

export interface DeskFile {
  path: string;
  size: number;
}

interface TestCase {
  id: string;
  name: string;
}

interface Mutant {
  id: string;
  status: string;
  coveredBy?: string[];
  killedBy?: string[];
}

export interface DeskMutationReport {
  files: Record<string, { mutants: Mutant[] }>;
  testFiles?: Record<string, { tests: TestCase[] }>;
}

const ordinal = (left: string, right: string) => (left < right ? -1 : Number(left > right));

export function filesMatching(files: readonly DeskFile[], mutatePatterns: readonly string[]): DeskFile[] {
  const excluded = mutatePatterns.filter((pattern) => pattern.startsWith("!")).map((pattern) => pattern.slice(1));
  const included = mutatePatterns.filter((pattern) => !pattern.startsWith("!"));
  return files.filter(({ path }) => included.some((pattern) => matchesGlob(path, pattern)) && !excluded.some((pattern) => matchesGlob(path, pattern)));
}

export function sharedBetweenRunners(files: readonly DeskFile[], parts: number): string[][] {
  const runners = Array.from({ length: parts }, () => ({ size: 0, paths: [] as string[] }));
  for (const file of [...files].sort((left, right) => right.size - left.size || ordinal(left.path, right.path))) {
    const lightest = runners.reduce((lighter, runner) => (runner.size < lighter.size ? runner : lighter), runners[0]);
    lightest.size += file.size;
    lightest.paths.push(file.path);
  }
  for (const { paths } of runners) {
    paths.sort(ordinal);
  }
  return runners.map(({ paths }) => paths);
}

export function mergedDeskMutation(reportsByPart: ReadonlyMap<number, DeskMutationReport>, parts: readonly (readonly string[])[]): DeskMutationReport {
  const [newest] = reportsByPart.values();
  if (newest === undefined) {
    throw new Error("no part of the desk mutation left a report");
  }
  const testFiles: Record<string, { tests: TestCase[] }> = {};
  const mergedTestIds = new Map<string, string>();
  const testIdsOf = (report: DeskMutationReport) => {
    const mergedIds = new Map<string, string>();
    for (const [testFile, described] of Object.entries(report.testFiles ?? {})) {
      testFiles[testFile] ??= { ...described, tests: [] };
      for (const test of described.tests) {
        const key = `${testFile}\n${test.name}`;
        let id = mergedTestIds.get(key);
        if (id === undefined) {
          id = `${mergedTestIds.size}`;
          mergedTestIds.set(key, id);
          testFiles[testFile].tests.push({ ...test, id });
        }
        mergedIds.set(test.id, id);
      }
    }
    return mergedIds;
  };
  const files: DeskMutationReport["files"] = {};
  let mutants = 0;
  const pathsLeftByMissingParts = parts.filter((_, index) => !reportsByPart.has(index + 1)).flat();
  for (const [part, report] of reportsByPart) {
    const mergedIds = testIdsOf(report);
    const inMergedIds = (ids: string[] | undefined) => ids?.flatMap((id) => mergedIds.get(id) ?? []);
    for (const path of [...(parts[part - 1] ?? []), ...(report === newest ? pathsLeftByMissingParts : [])]) {
      const file = report.files[path];
      if (file !== undefined) {
        files[path] = {
          ...file,
          mutants: file.mutants.map((mutant) => ({ ...mutant, id: `${mutants++}`, coveredBy: inMergedIds(mutant.coveredBy), killedBy: inMergedIds(mutant.killedBy) })),
        };
      }
    }
  }
  return { ...newest, files, testFiles };
}
