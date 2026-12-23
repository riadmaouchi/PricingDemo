export type FindingsByFile = Record<string, Record<string, number>>;

type SarifReport = {
  runs?: {
    results?: {
      ruleId: string;
      level?: string;
      locations?: { physicalLocation?: { artifactLocation?: { uri?: string } } }[];
    }[];
  }[];
};

const blockingLevels = new Set(["error", "warning"]);

export function findingsByFile(report: SarifReport): FindingsByFile {
  const findings: FindingsByFile = {};
  for (const run of report.runs ?? []) {
    for (const result of run.results ?? []) {
      if (!blockingLevels.has(result.level ?? "warning")) {
        continue;
      }
      const file = result.locations?.[0]?.physicalLocation?.artifactLocation?.uri ?? "(solution)";
      const rules = (findings[file] ??= {});
      rules[result.ruleId] = (rules[result.ruleId] ?? 0) + 1;
    }
  }
  return sorted(findings);
}

export function regressions(baseline: FindingsByFile, found: FindingsByFile): string[] {
  return Object.entries(found).flatMap(([file, rules]) =>
    Object.entries(rules)
      .filter(([rule, count]) => count > (baseline[file]?.[rule] ?? 0))
      .map(([rule, count]) => `${file}: ${rule} ${count} finding(s), baseline ${baseline[file]?.[rule] ?? 0}`),
  );
}

export function improvements(baseline: FindingsByFile, found: FindingsByFile, inspectedFiles?: string[]): string[] {
  const inspected = inspectedFiles ? new Set(inspectedFiles) : undefined;
  return Object.entries(baseline)
    .filter(([file]) => !inspected || inspected.has(file))
    .flatMap(([file, rules]) =>
      Object.entries(rules)
        .filter(([rule, count]) => (found[file]?.[rule] ?? 0) < count)
        .map(([rule, count]) => `${file}: ${rule} ${found[file]?.[rule] ?? 0} finding(s), baseline ${count}; record the lower baseline`),
    );
}

export function totalOf(findings: FindingsByFile): number {
  return Object.values(findings).reduce((total, rules) => total + Object.values(rules).reduce((sum, count) => sum + count, 0), 0);
}

function sorted(findings: FindingsByFile): FindingsByFile {
  return Object.fromEntries(
    Object.keys(findings)
      .sort((left, right) => left.localeCompare(right))
      .map((file) => [file, Object.fromEntries(Object.entries(findings[file]).sort(([left], [right]) => left.localeCompare(right)))]),
  );
}

export function verdictOf(baseline: FindingsByFile, found: FindingsByFile, inspectedFiles?: string[]): { passed: boolean; lines: string[] } {
  const worse = regressions(baseline, found);
  const lines = [...worse, ...improvements(baseline, found, inspectedFiles)];
  if (worse.length === 0) {
    const scope = inspectedFiles ? `of the ${inspectedFiles.length} inspected file(s)` : `of ${totalOf(baseline)}`;
    lines.push(`code inspection: ${totalOf(found)} finding(s), none above the baseline ${scope}`);
  }
  return { passed: worse.length === 0, lines };
}

export const generatedSources = ["**/obj/**", "**/*.g.cs", "**/*.Designer.cs", "**/*.generated.cs", "**/Persistence/Migrations/*.cs"];

export function inspectedFilesOf(files: string): string[] | undefined {
  if (files.trim() === "*") {
    return undefined;
  }
  const inspected = [...new Set(files.split(",").map((file) => (file.trim().split("#")[0] ?? "")).filter((file) => file.endsWith(".cs")))].sort((left, right) => left.localeCompare(right));
  return inspected.length > 0 ? inspected : undefined;
}
