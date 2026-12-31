const scenarioFile = /^web\/e2e\/([A-Za-z]+)\.spec\.ts$/;
const recordedOnTheWorkstation = new Set(["visual"]);

const apiSources = [/^api\/(?!messages\.json$|client-api\.json$)[\w-]+\.json$/, /^src\/(\w+)\/\1\.Api\/.+\.cs$/, /^src\/Quoting\/Quoting\.Backtester\/.+\.cs$/, /^src\/Platform\/HttpApiConventions\//, /^eng\/apiConformance(Command)?\.ts$/];

export const touchesAnApi = (path: string) => apiSources.some((source) => source.test(path));

export function changedScenariosOf(changedFiles: readonly string[]): string[] {
  const names = changedFiles.flatMap((path) => scenarioFile.exec(path.trim())?.[1] ?? (touchesAnApi(path.trim()) ? ["apiConformance"] : []));
  return [...new Set(names)].filter((name) => !recordedOnTheWorkstation.has(name)).sort((left, right) => left.localeCompare(right, "en"));
}
