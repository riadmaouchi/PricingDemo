export type Renames = ReadonlyMap<string, string>;

export type IncrementalReport = {
  files?: Record<string, unknown>;
  testFiles?: Record<string, unknown>;
  [key: string]: unknown;
};

export function deskRenamesOf(nameStatus: string, deskFolder = "web/"): Renames {
  const renames = new Map<string, string>();
  for (const line of nameStatus.split("\n")) {
    const [status = "", from = "", to = ""] = line.split("\t");
    if (status.startsWith("R") && from.startsWith(deskFolder) && to.startsWith(deskFolder)) {
      renames.set(from.slice(deskFolder.length), to.slice(deskFolder.length));
    }
  }
  return renames;
}

const renamedKeys = (entries: Record<string, unknown> | undefined, renames: Renames): Record<string, unknown> | undefined =>
  entries === undefined ? undefined : Object.fromEntries(Object.entries(entries).map(([path, value]) => [renames.get(path) ?? path, value]));

export function baselineFollowingRenames(report: IncrementalReport, renames: Renames): IncrementalReport {
  if (renames.size === 0) {
    return report;
  }
  return { ...report, files: renamedKeys(report.files, renames), testFiles: renamedKeys(report.testFiles, renames) };
}

export function baselineCommitOf(matchedCacheKey: string): string | null {
  const commit = /-([0-9a-f]{40})$/.exec(matchedCacheKey.trim())?.[1];
  return commit ?? null;
}
