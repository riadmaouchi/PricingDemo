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

export function testsOnlyAddedToOf(unifiedDiff: string): Set<string> {
  const onlyAddedTo = new Set<string>();
  const created = new Set<string>();
  let removesATestFile = false;
  let before = "";
  let file: string | null = null;
  for (const line of unifiedDiff.split("\n")) {
    if (line.startsWith("diff --git ")) {
      file = null;
      continue;
    }
    if (file === null && line.startsWith("--- ")) {
      before = line.slice(4).trim().replace(/^a\//, "");
      continue;
    }
    if (file === null && line.startsWith("+++ ")) {
      const target = line.slice(4).trim();
      file = target.replace(/^b\//, "");
      if (target === "/dev/null") {
        removesATestFile ||= isTest(before);
      } else if (isTest(file)) {
        onlyAddedTo.add(file);
        if (before === "/dev/null") {
          created.add(file);
        }
      }
      continue;
    }
    const removed = /^@@ -\d+(?:,(\d+))? \+/.exec(line);
    if (file !== null && removed !== null && removed[1] !== "0") {
      onlyAddedTo.delete(file);
    }
  }
  return removesATestFile ? new Set([...onlyAddedTo].filter((path) => !created.has(path))) : onlyAddedTo;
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
      return ranges === undefined || ranges.length === 0 ? path : `${path}#${ranges.map((range) => `${range.first}-${range.last}`).join("+")}`;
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
