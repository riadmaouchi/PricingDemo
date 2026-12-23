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

export function withChangedLines(mutatedFiles: string, changedLines: ReadonlyMap<string, LineRange[]>): string {
  if (mutatedFiles === "*" || mutatedFiles === "") {
    return mutatedFiles;
  }
  return mutatedFiles
    .split(",")
    .map((path) => {
      const ranges = path.startsWith("src/") ? changedLines.get(path) : undefined;
      return ranges === undefined || ranges.length === 0 ? path : `${path}#${ranges.map((range) => `${range.first}-${range.last}`).join("+")}`;
    })
    .join(",");
}
