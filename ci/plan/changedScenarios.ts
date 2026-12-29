const scenarioFile = /^web\/e2e\/([A-Za-z]+)\.spec\.ts$/;
const recordedOnTheWorkstation = new Set(["visual"]);

export function changedScenariosOf(changedFiles: readonly string[]): string[] {
  const names = changedFiles.flatMap((path) => scenarioFile.exec(path.trim())?.[1] ?? []);
  return [...new Set(names)].filter((name) => !recordedOnTheWorkstation.has(name)).sort((left, right) => left.localeCompare(right, "en"));
}
