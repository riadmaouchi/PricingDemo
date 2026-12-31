export type LineRange = { first: number; last: number };

export function changedLinesOf(unifiedDiff: string): Map<string, LineRange[]> {
  const lines = new Map<string, LineRange[]>();
  let file: string | null = null;
  for (const line of unifiedDiff.split("\n")) {
    if (line.startsWith("+++ ")) {
      const target = line.slice(4).trim();
      file = target === "/dev/null" ? null : target.replace(/^b\//, "");
      continue;
    }
    const hunk = /^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@/.exec(line);
    if (file === null || hunk === null) {
      continue;
    }
    const first = Number(hunk[1]);
    const count = hunk[2] === undefined ? 1 : Number(hunk[2]);
    if (count > 0) {
      lines.set(file, [...(lines.get(file) ?? []), { first, last: first + count - 1 }]);
    }
  }
  return lines;
}

const isTest = (path: string) => (path.startsWith("tests/") && path.endsWith(".cs")) || (path.startsWith("web/") && /\.test\.tsx?$/.test(path));

interface ComparedFile {
  before: string;
  after: string;
  losesLines: boolean;
}

const nowhere = "/dev/null";

function comparedFilesOf(unifiedDiff: string): ComparedFile[] {
  return unifiedDiff.split(/^diff --git /m).flatMap((section) => {
    const lines = section.split("\n");
    const firstHunk = lines.findIndex((line) => line.startsWith("@@ "));
    const header = firstHunk === -1 ? lines : lines.slice(0, firstHunk);
    const named = (mark: string) => header.find((line) => line.startsWith(mark))?.slice(mark.length).trim();
    const after = named("+++ ");
    if (after === undefined) {
      return [];
    }
    const losesLines = lines.some((line) => /^@@ -\d+(?!,0 )(?:,\d+)? \+/.test(line));
    return [{ before: (named("--- ") ?? "").replace(/^a\//, ""), after: after.replace(/^b\//, ""), losesLines }];
  });
}

export function testsOnlyAddedToOf(unifiedDiff: string): Set<string> {
  const files = comparedFilesOf(unifiedDiff);
  const removesATestFile = files.some((file) => file.after === nowhere && isTest(file.before));
  const onlyAddedTo = files.filter((file) => isTest(file.after) && !file.losesLines && !(removesATestFile && file.before === nowhere));
  return new Set(onlyAddedTo.map((file) => file.after));
}

export const onlyAddedToMark = "#only-added-to";

export function withChangedLines(
  mutatedFiles: string,
  changedLines: ReadonlyMap<string, LineRange[]>,
  testsOnlyAddedTo: ReadonlySet<string> = new Set(),
): string {
  if (mutatedFiles === "*" || mutatedFiles === "") {
    return mutatedFiles;
  }
  return mutatedFiles
    .split(",")
    .map((path) => {
      if (testsOnlyAddedTo.has(path)) {
        return `${path}${onlyAddedToMark}`;
      }
      const ranges = path.startsWith("src/") ? changedLines.get(path) : undefined;
      return ranges === undefined || ranges.length === 0 ? path : [path, ranges.map(({ first, last }) => `${first}-${last}`).join("+")].join("#");
    })
    .join(",");
}

export function deskFilesWithChangedLines(
  mutatedDeskFiles: string,
  changedFiles: readonly string[],
  changedLines: ReadonlyMap<string, LineRange[]>,
  testsOnlyAddedTo: ReadonlySet<string>,
): string {
  if (mutatedDeskFiles === "*" || mutatedDeskFiles === "") {
    return mutatedDeskFiles;
  }
  return mutatedDeskFiles
    .split(",")
    .flatMap((file) => {
      const ranges = changedLines.get(`web/${file}`) ?? [];
      const testOfFile = [".test.ts", ".test.tsx"].map((ending) => `web/${file.replace(/\.tsx?$/, "")}${ending}`).find((path) => changedFiles.includes(path));
      const retestsTheWholeFile = ranges.length === 0 || (testOfFile !== undefined && !testsOnlyAddedTo.has(testOfFile));
      return retestsTheWholeFile ? [file] : ranges.map(({ first, last }) => `${file}:${first}-${last}`);
    })
    .join(",");
}
